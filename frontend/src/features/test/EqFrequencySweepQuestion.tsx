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
  const [selectedHz, setSelectedHz] = useState<number | null>(null);
  const [hoverHz, setHoverHz] = useState<number | null>(null);
  const pickedRef = useRef(false);
  const cuePlayedForRef = useRef<number | null>(null);
  const [playing, setPlaying] = useState(false);
  const [hearDry, setHearDry] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();
  const [seenQuestionIndex, setSeenQuestionIndex] = useState(question.questionIndex);
  if (seenQuestionIndex !== question.questionIndex) {
    setSeenQuestionIndex(question.questionIndex);
    setSelectedHz(null);
    setHoverHz(null);
    pickedRef.current = false;
    cuePlayedForRef.current = null;
  }

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    studentFrequencyHz?: number;
    targetFrequencyHz?: number;
    gainDb?: number;
    q?: number;
    octaveError?: number;
    centsError?: number;
    toleranceOctaves?: number;
  } | null;
  const displayHz = locked ? (evalData?.studentFrequencyHz ?? selectedHz) : hoverHz;
  const answerBand =
    locked && evalData?.targetFrequencyHz != null && evalData.gainDb != null && evalData.q != null
      ? {
          frequencyHz: evalData.targetFrequencyHz,
          gainDb: evalData.gainDb,
          q: evalData.q
        }
      : null;

  useEffect(() => {
    setSelectedHz(null);
    setHoverHz(null);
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
      .then(async () => {
        if (cancelled) {
          return;
        }
        setAudioReady(true);
        player.setEffect({
          kind: "eq",
          frequencyHz: targetFreqHz,
          gainDb: signedTargetGainDb,
          q: targetQ,
          referencePadDb
        });
        player.setVolume(volume);
        player.setHearDry(false);
        try {
          await player.play();
          if (!cancelled) {
            setPlaying(true);
          }
        } catch (cause) {
          if (!cancelled && !(cause instanceof DOMException && cause.name === "NotAllowedError")) {
            setAudioError(audioFailureMessage(cause));
          }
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

  function pickFrequency(hz: number) {
    if (locked || submitting || pickedRef.current) {
      return;
    }
    pickedRef.current = true;
    setSelectedHz(hz);
    onSubmitAnswer({ answer: { frequencyHz: hz } });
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

      <div className="mt-6 space-y-4">
        <div className="flex flex-wrap items-baseline justify-between gap-2 px-1">
          <div>
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
              {locked ? "Odabrana frekvencija" : "Frekvencija na kursoru"}
            </p>
            <p className={`tabular mt-1 text-3xl font-semibold tracking-tight ${locked ? "text-warn" : "text-accent"}`}>
              {displayHz != null ? formatCursorHz(displayHz) : "—"}
            </p>
          </div>
          <p className="text-xs text-muted">
            Logaritamska skala (20 Hz – 20 kHz) · Tolerancija: ±{toleranceOctaves.toFixed(2)} okt.
            {!locked ? " · Klikni na graf za odgovor" : ""}
          </p>
        </div>

        <EqMoveGraph
          band={answerBand}
          hoverHz={locked || submitting ? null : hoverHz}
          studentHz={locked ? (evalData?.studentFrequencyHz ?? selectedHz) : null}
          toleranceOctaves={toleranceOctaves}
          interactive
          locked={locked}
          isCorrect={feedback?.isCorrect}
          onHoverHz={setHoverHz}
          onPickHz={pickFrequency}
        />
      </div>

      {feedback && evalData && (
        <div className="mt-6 space-y-4">
          <div className="rounded-2xl border border-line bg-panel p-5">
            <p className="text-sm text-ink">
              Ciljana frekvencija:{" "}
              <strong className="tabular">{formatHz(Math.round(evalData.targetFrequencyHz ?? 0))}</strong>
              {evalData.gainDb != null ? ` (${formatGain(evalData.gainDb)})` : ""} · Tvoj odgovor:{" "}
              <strong className="tabular text-warn">
                {formatHz(Math.round(evalData.studentFrequencyHz ?? selectedHz ?? 0))}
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
        </div>
      )}

      {submitError && <p className="mt-4 text-sm text-bad">{submitError}</p>}
    </>
  );
}
