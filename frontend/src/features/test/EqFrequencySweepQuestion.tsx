import { useEffect, useRef, useState } from "react";
import { playAnswerCue } from "../../audio/answerCue";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClientDspPlayer } from "../../audio/useClientDspPlayer";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { EqListenBar } from "../listen/EqListenBar";
import { EqMoveGraph } from "../listen/EqMoveGraph";
import { SignalCompare } from "../listen/SignalCompare";
import { formatGain, formatHz } from "../../lib/format";
import { strings } from "../../lib/strings";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

const MIN_HZ = 20;
const MAX_HZ = 20000;
const LOG_MIN = Math.log2(MIN_HZ);
const LOG_MAX = Math.log2(MAX_HZ);
const LOG_SPAN = LOG_MAX - LOG_MIN; // ~9.9658 octaves — every octave has identical visual width
const SCALE_TICKS = [20, 40, 80, 160, 315, 630, 1250, 2500, 5000, 10000, 20000];

export function freqToNorm(hz: number): number {
  const clamped = Math.min(MAX_HZ, Math.max(MIN_HZ, hz));
  return (Math.log2(clamped) - LOG_MIN) / LOG_SPAN;
}

export function normToFreq(norm: number): number {
  const clamped = Math.min(1, Math.max(0, norm));
  return Math.round(2 ** (LOG_MIN + clamped * LOG_SPAN) * 10) / 10;
}

export function toleranceWidthFraction(toleranceOctaves: number): number {
  return (2 * toleranceOctaves) / LOG_SPAN;
}

export function formatCursorHz(hz: number): string {
  const rounded = Math.round(hz);
  if (rounded >= 1000) {
    return `${Number((rounded / 1000).toFixed(2))} kHz`;
  }
  return `${rounded} Hz`;
}

export function EqFrequencySweepQuestion({
  question,
  feedback,
  submitting,
  submitError,
  onSubmitAnswer,
  onContinue,
  continueRef,
  hotkeysDisabled
}: QuestionRendererProps) {
  const payload = (question.promptPayload ?? {}) as {
    direction?: string;
    toleranceOctaves?: number;
    referencePadDb?: number;
  };
  const toleranceOctaves = payload.toleranceOctaves ?? 0.5;
  const referencePadDb = payload.referencePadDb ?? -6.0;
  const targetDsp = (question.clientDsp ?? {}) as {
    direction?: string;
    frequencyHz?: number;
    gainDb?: number;
    q?: number;
  };
  const signedTargetGainDb =
    targetDsp.direction === "cut"
      ? -Math.abs(targetDsp.gainDb ?? 6)
      : Math.abs(targetDsp.gainDb ?? 6);
  const targetFreqHz = targetDsp.frequencyHz ?? 1000;
  const targetQ = targetDsp.q ?? 1.4;

  const player = useClientDspPlayer();
  const [selectedNorm, setSelectedNorm] = useState(0.5);
  const [hoverNorm, setHoverNorm] = useState<number | null>(null);
  const pickedRef = useRef(false);
  const cuePlayedForRef = useRef<number | null>(null);
  const [playing, setPlaying] = useState(false);
  const [hearDry, setHearDry] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();
  const trackRef = useRef<HTMLDivElement>(null);

  const locked = Boolean(feedback);
  const selectedHz = normToFreq(selectedNorm);
  const evalData = (feedback?.evaluation ?? null) as {
    studentFrequencyHz?: number;
    targetFrequencyHz?: number;
    gainDb?: number;
    q?: number;
    octaveError?: number;
    centsError?: number;
    toleranceOctaves?: number;
  } | null;

  useEffect(() => {
    setSelectedNorm(0.5);
    setHoverNorm(null);
    pickedRef.current = false;
    cuePlayedForRef.current = null;
    setHearDry(false);
  }, [question.questionIndex]);

  useEffect(() => {
    if (!feedback) {
      return;
    }
    if (cuePlayedForRef.current === question.questionIndex) {
      return;
    }
    cuePlayedForRef.current = question.questionIndex;
    void playAnswerCue(feedback.isCorrect);
  }, [feedback, question.questionIndex]);

  useEffect(() => {
    if (submitError) {
      pickedRef.current = false;
    }
  }, [submitError]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    player.setEffect({
      kind: "eq",
      frequencyHz: targetFreqHz,
      gainDb: signedTargetGainDb,
      q: targetQ,
      referencePadDb
    });
    void player
      .load(question.audio.url)
      .then(() => {
        if (!cancelled) {
          setAudioReady(true);
        }
      })
      .catch((cause) => {
        if (!cancelled) {
          setAudioError(audioFailureMessage(cause));
        }
      });
    return () => {
      cancelled = true;
    };
  }, [player, question.questionIndex, question.audio.url, targetFreqHz, signedTargetGainDb, targetQ, referencePadDb]);

  function toggleDry(next: boolean) {
    setHearDry(next);
    player.setHearDry(next);
  }

  function play() {
    if (!audioReady) {
      return;
    }
    player.setEffect({
      kind: "eq",
      frequencyHz: targetFreqHz,
      gainDb: signedTargetGainDb,
      q: targetQ,
      referencePadDb
    });
    player.setVolume(volume);
    player.setHearDry(hearDry);
    void player
      .play()
      .then(() => setPlaying(true))
      .catch((cause) => setAudioError(audioFailureMessage(cause)));
  }

  function stop() {
    player.stop();
    setPlaying(false);
  }

  useListenHotkeys({
    enabled: audioReady && !hotkeysDisabled,
    onTogglePlay: () => (playing ? stop() : play()),
    onToggleCompare: () => toggleDry(!hearDry),
    advanceTarget: continueRef
  });

  function normFromPointer(clientX: number): number {
    const rect = trackRef.current?.getBoundingClientRect();
    if (!rect || rect.width <= 0) {
      return selectedNorm;
    }
    return Math.min(1, Math.max(0, (clientX - rect.left) / rect.width));
  }

  const bandFrac = toleranceWidthFraction(toleranceOctaves);
  const previewCenter = hoverNorm ?? selectedNorm;
  const cursorHz = hoverNorm != null ? normToFreq(hoverNorm) : null;
  const targetNorm = evalData?.targetFrequencyHz != null ? freqToNorm(evalData.targetFrequencyHz) : null;

  function pickFrequency(clientX: number) {
    if (locked || submitting || pickedRef.current) {
      return;
    }
    const norm = normFromPointer(clientX);
    pickedRef.current = true;
    setSelectedNorm(norm);
    onSubmitAnswer({ answer: { frequencyHz: normToFreq(norm) } });
  }

  return (
    <>
      <div className="mt-5 space-y-3">
        <EqListenBar
          playing={playing}
          disabled={!audioReady}
          error={audioError}
          volume={volume}
          onPlay={play}
          onStop={stop}
          onVolumeChange={(next) => {
            setVolume(next);
            player.setVolume(next);
          }}
        />
        <SignalCompare source={hearDry} disabled={!audioReady} onSelect={toggleDry} />
      </div>

      <div className="mt-6 rounded-2xl border border-line bg-panel p-6 space-y-5">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <div>
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
              {locked ? "Odabrana frekvencija" : "Frekvencija na kursoru"}
            </p>
            <p className={`tabular mt-1 text-3xl font-semibold tracking-tight ${locked ? "text-warn" : "text-accent"}`}>
              {locked
                ? formatCursorHz(selectedHz)
                : cursorHz != null
                  ? formatCursorHz(cursorHz)
                  : "—"}
            </p>
          </div>
          <p className="text-xs text-muted">
            Logaritamska skala (20 Hz – 20 kHz) · Tolerancija: ±{toleranceOctaves.toFixed(2)} okt.
            {!locked ? " · Klikni na skalu za odgovor" : ""}
          </p>
        </div>

        {/* Interactive log-frequency scale with equal octave width and hover tolerance band */}
        <div className="select-none">
          <div
            ref={trackRef}
            role="presentation"
            onMouseMove={(e) => {
              if (!locked && !submitting) {
                setHoverNorm(normFromPointer(e.clientX));
              }
            }}
            onMouseLeave={() => setHoverNorm(null)}
            onClick={(e) => pickFrequency(e.clientX)}
            className={`relative h-24 w-full overflow-hidden rounded-xl border border-line bg-panel-2 ${
              locked || submitting ? "cursor-default" : "cursor-crosshair"
            }`}
          >
            {/* Octave grid lines */}
            {SCALE_TICKS.map((hz) => {
              const leftPct = freqToNorm(hz) * 100;
              return (
                <div
                  key={hz}
                  className="pointer-events-none absolute top-0 bottom-0 w-px bg-line/60"
                  style={{ left: `${leftPct}%` }}
                />
              );
            })}

            {/* Pre-submit cursor/selection tolerance band (constant pixel width across scale) */}
            {!locked && hoverNorm != null && (
              <div
                aria-hidden="true"
                className="pointer-events-none absolute top-0 bottom-0 border-x border-accent/50 bg-accent/15 transition-none"
                style={{
                  left: `${(previewCenter - bandFrac / 2) * 100}%`,
                  width: `${bandFrac * 100}%`
                }}
              />
            )}

            {/* Post-submit target tolerance zone and exact target marker */}
            {locked && targetNorm !== null && (
              <>
                <div
                  aria-hidden="true"
                  className="pointer-events-none absolute top-0 bottom-0 border-x border-good/70 bg-good/20"
                  style={{
                    left: `${(targetNorm - bandFrac / 2) * 100}%`,
                    width: `${bandFrac * 100}%`
                  }}
                />
                <div
                  aria-hidden="true"
                  className="pointer-events-none absolute top-0 bottom-0 w-0.5 bg-good"
                  style={{ left: `${targetNorm * 100}%` }}
                />
              </>
            )}

            {!locked && hoverNorm != null && cursorHz != null && (
              <>
                <div
                  aria-hidden="true"
                  className="pointer-events-none absolute top-0 bottom-0 w-px bg-accent"
                  style={{ left: `${hoverNorm * 100}%` }}
                />
                <div
                  className="pointer-events-none absolute z-10 -translate-x-1/2"
                  style={{ left: `${hoverNorm * 100}%`, top: 6 }}
                >
                  <span className="whitespace-nowrap rounded-md bg-accent px-2 py-0.5 text-[11px] font-semibold text-on-accent tabular">
                    {formatCursorHz(cursorHz)}
                  </span>
                </div>
              </>
            )}

            {locked && (
              <>
                <div
                  aria-hidden="true"
                  className="pointer-events-none absolute top-0 bottom-0 z-[1] w-1 -translate-x-1/2 bg-warn"
                  style={{ left: `${selectedNorm * 100}%` }}
                />
                <div
                  className="pointer-events-none absolute z-[2] -translate-x-1/2"
                  style={{ left: `${selectedNorm * 100}%`, top: 6 }}
                >
                  <span className="whitespace-nowrap rounded-md bg-warn px-2 py-0.5 text-[11px] font-semibold text-bg tabular">
                    {formatCursorHz(selectedHz)}
                  </span>
                </div>
              </>
            )}
          </div>

          <div className="relative mt-2 h-5 text-[11px] text-muted">
            {SCALE_TICKS.map((hz) => {
              const leftPct = freqToNorm(hz) * 100;
              const align = hz === 20 ? "translate-x-0" : hz === 20000 ? "-translate-x-full" : "-translate-x-1/2";
              return (
                <span
                  key={hz}
                  className={`tabular absolute ${align}`}
                  style={{ left: `${leftPct}%` }}
                >
                  {hz >= 1000 ? `${hz / 1000}k` : hz}
                </span>
              );
            })}
          </div>
        </div>

      </div>

      {feedback && evalData && (
        <div className="mt-6 space-y-4">
          <div className="rounded-2xl border border-line bg-panel p-5">
            <p className="text-sm text-ink">
              Ciljana frekvencija:{" "}
              <strong className="tabular">{formatHz(Math.round(evalData.targetFrequencyHz ?? 0))}</strong>
              {evalData.gainDb != null ? ` (${formatGain(evalData.gainDb)})` : ""} · Tvoj odgovor:{" "}
              <strong className="tabular text-warn">
                {formatHz(Math.round(evalData.studentFrequencyHz ?? selectedHz))}
              </strong>
            </p>
          </div>

          <Button
            ref={continueRef}
            className="w-full py-3.5 text-base"
            onClick={() => {
              if (!feedback.nextQuestion) {
                stop();
              } else {
                toggleDry(false);
              }
              onContinue();
            }}
          >
            {feedback.nextQuestion ? strings.next : strings.finishTest}
          </Button>

          {evalData.targetFrequencyHz != null && evalData.gainDb != null && evalData.q != null && (
            <EqMoveGraph
              band={{
                frequencyHz: evalData.targetFrequencyHz,
                gainDb: evalData.gainDb,
                q: evalData.q
              }}
            />
          )}
        </div>
      )}

      {submitError && <p className="mt-4 text-sm text-bad">{submitError}</p>}
    </>
  );
}
