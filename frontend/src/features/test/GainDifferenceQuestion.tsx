import { useEffect, useState } from "react";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClientDspPlayer } from "../../audio/useClientDspPlayer";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { EqListenBar } from "../listen/EqListenBar";
import { SignalCompare } from "../listen/SignalCompare";
import { strings } from "../../lib/strings";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

function formatDb(value: number): string {
  const fixed = Number(value.toFixed(1));
  if (fixed === 0) {
    return "0 dB";
  }
  return fixed > 0 ? `+${fixed} dB` : `${fixed} dB`;
}

export function GainDifferenceQuestion({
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
    toleranceDb?: number;
    referencePadDb?: number;
  };
  const toleranceDb = payload.toleranceDb ?? 2.0;
  const referencePadDb = payload.referencePadDb ?? -12.0;
  const targetGainDb = ((question.clientDsp ?? {}) as { gainDb?: number }).gainDb ?? 0;

  const player = useClientDspPlayer();
  const [gainDb, setGainDb] = useState(0);
  const [playing, setPlaying] = useState(false);
  const [hearDry, setHearDry] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    studentGainDb?: number;
    targetGainDb?: number;
    errorDb?: number;
    toleranceDb?: number;
  } | null;

  useEffect(() => {
    setGainDb(0);
    setHearDry(false);
  }, [question.questionIndex]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    player.setEffect({ kind: "gain", gainDb: targetGainDb, referencePadDb });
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
  }, [player, question.questionIndex, question.audio.url, targetGainDb, referencePadDb]);

  function toggleDry(next: boolean) {
    setHearDry(next);
    player.setHearDry(next);
  }

  function play() {
    if (!audioReady) {
      return;
    }
    player.setEffect({ kind: "gain", gainDb: targetGainDb, referencePadDb });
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

  const dbToPct = (v: number) => ((v + 12) / 24) * 100;
  const tolWidthPct = ((toleranceDb * 2) / 24) * 100;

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
              Procijenjena promjena glasnoće
            </p>
            <p className="tabular mt-1 text-3xl font-semibold tracking-tight text-accent">
              {formatDb(gainDb)}
            </p>
          </div>
          <p className="text-xs text-muted">
            Skala: -12 dB do +12 dB · Tolerancija: ±{toleranceDb} dB
          </p>
        </div>

        <div className="relative h-14 w-full overflow-hidden rounded-xl border border-line bg-panel-2">
          {[-12, -6, 0, 6, 12].map((tick) => (
            <div
              key={tick}
              className={`pointer-events-none absolute top-0 bottom-0 w-px ${
                tick === 0 ? "bg-muted/60" : "bg-line/70"
              }`}
              style={{ left: `${dbToPct(tick)}%` }}
            />
          ))}

          {!locked && (
            <div
              aria-hidden="true"
              className="pointer-events-none absolute top-0 bottom-0 border-x border-accent/50 bg-accent/15"
              style={{
                left: `${dbToPct(gainDb) - tolWidthPct / 2}%`,
                width: `${tolWidthPct}%`
              }}
            />
          )}

          {locked && evalData?.targetGainDb != null && (
            <>
              <div
                aria-hidden="true"
                className="pointer-events-none absolute top-0 bottom-0 border-x border-good/70 bg-good/20"
                style={{
                  left: `${dbToPct(evalData.targetGainDb) - tolWidthPct / 2}%`,
                  width: `${tolWidthPct}%`
                }}
              />
              <div
                aria-hidden="true"
                className="pointer-events-none absolute top-0 bottom-0 w-0.5 bg-good"
                style={{ left: `${dbToPct(evalData.targetGainDb)}%` }}
              />
            </>
          )}

          <div
            aria-hidden="true"
            className={`pointer-events-none absolute top-0 bottom-0 w-0.5 ${
              locked ? (feedback?.isCorrect ? "bg-good" : "bg-bad") : "bg-accent"
            }`}
            style={{ left: `${dbToPct(gainDb)}%` }}
          />
        </div>

        <div className="flex justify-between text-xs font-medium text-muted">
          <span>-12 dB</span>
          <span>-6 dB</span>
          <span>0 dB</span>
          <span>+6 dB</span>
          <span>+12 dB</span>
        </div>

        <input
          type="range"
          min={-12}
          max={12}
          step={0.5}
          value={gainDb}
          disabled={locked || submitting}
          aria-label="Promjena glasnoće (-12 dB do +12 dB)"
          onChange={(e) => setGainDb(Number(e.target.value))}
          className="h-2.5 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-50"
        />

        {!locked && (
          <Button
            className="w-full py-3.5 text-base"
            disabled={submitting}
            onClick={() => onSubmitAnswer({ answer: { gainDb } })}
          >
            Potvrdi procjenu ({formatDb(gainDb)})
          </Button>
        )}
      </div>

      {feedback && evalData && (
        <div className="mt-6 space-y-4">
          <div
            className={`rounded-2xl border p-5 ${
              feedback.isCorrect
                ? "border-good bg-good/12 text-good"
                : "border-bad bg-bad/12 text-bad"
            }`}
          >
            <p className="text-lg font-semibold">
              {feedback.isCorrect ? strings.correct : strings.incorrect}
            </p>
            <p className="mt-1 text-sm text-ink">
              Ciljana promjena:{" "}
              <strong className="tabular">{formatDb(evalData.targetGainDb ?? 0)}</strong> · Tvoj odgovor:{" "}
              <strong className="tabular">{formatDb(evalData.studentGainDb ?? gainDb)}</strong> · Odstupanje:{" "}
              <strong className="tabular">{formatDb(evalData.errorDb ?? 0)}</strong>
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
