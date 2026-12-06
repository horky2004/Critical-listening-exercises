import { useEffect, useState } from "react";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClientDspPlayer } from "../../audio/useClientDspPlayer";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { EqListenBar } from "../listen/EqListenBar";
import { strings } from "../../lib/strings";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

function formatPan(pan: number): string {
  if (pan === 0) {
    return "0 (Centar)";
  }
  return pan < 0 ? `${pan} (Lijevo)` : `+${pan} (Desno)`;
}

export function StereoPanQuestion({
  question,
  feedback,
  submitting,
  submitError,
  onSubmitAnswer,
  onContinue,
  continueRef,
  hotkeysDisabled
}: QuestionRendererProps) {
  const payload = (question.promptPayload ?? {}) as { tolerancePan?: number };
  const tolerancePan = payload.tolerancePan ?? 15;
  const targetPan = ((question.clientDsp ?? {}) as { pan?: number }).pan ?? 0;

  const player = useClientDspPlayer();
  const [pan, setPan] = useState(0);
  const [playing, setPlaying] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    studentPan?: number;
    targetPan?: number;
    error?: number;
    tolerancePan?: number;
  } | null;

  useEffect(() => {
    setPan(0);
  }, [question.questionIndex]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    player.setEffect({ kind: "pan", pan: targetPan });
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
  }, [player, question.questionIndex, question.audio.url, targetPan]);

  function play() {
    if (!audioReady) {
      return;
    }
    player.setEffect({ kind: "pan", pan: targetPan });
    player.setHearDry(false);
    player.setVolume(volume);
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
    advanceTarget: continueRef
  });

  const panToPct = (v: number) => ((v + 100) / 200) * 100;
  const tolWidthPct = (tolerancePan * 2 / 200) * 100;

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
        <p className="text-center text-sm text-muted">{strings.listenShortcutsClip}</p>
      </div>

      <div className="mt-6 rounded-2xl border border-line bg-panel p-6 space-y-5">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <div>
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
              Odabrana stereo pozicija
            </p>
            <p className="tabular mt-1 text-3xl font-semibold tracking-tight text-accent">
              {formatPan(pan)}
            </p>
          </div>
          <p className="text-xs text-muted">
            Skala: -100 (Hard L) do +100 (Hard R) · Tolerancija: ±{tolerancePan}
          </p>
        </div>

        <div className="relative h-14 w-full overflow-hidden rounded-xl border border-line bg-panel-2">
          {[-100, -50, 0, 50, 100].map((tick) => (
            <div
              key={tick}
              className={`pointer-events-none absolute top-0 bottom-0 w-px ${
                tick === 0 ? "bg-muted/60" : "bg-line/70"
              }`}
              style={{ left: `${panToPct(tick)}%` }}
            />
          ))}

          {!locked && (
            <div
              aria-hidden="true"
              className="pointer-events-none absolute top-0 bottom-0 border-x border-accent/50 bg-accent/15"
              style={{
                left: `${panToPct(pan) - tolWidthPct / 2}%`,
                width: `${tolWidthPct}%`
              }}
            />
          )}

          {locked && evalData?.targetPan != null && (
            <>
              <div
                aria-hidden="true"
                className="pointer-events-none absolute top-0 bottom-0 border-x border-good/70 bg-good/20"
                style={{
                  left: `${panToPct(evalData.targetPan) - tolWidthPct / 2}%`,
                  width: `${tolWidthPct}%`
                }}
              />
              <div
                aria-hidden="true"
                className="pointer-events-none absolute top-0 bottom-0 w-0.5 bg-good"
                style={{ left: `${panToPct(evalData.targetPan)}%` }}
              />
            </>
          )}

          <div
            aria-hidden="true"
            className={`pointer-events-none absolute top-0 bottom-0 w-0.5 ${
              locked ? (feedback?.isCorrect ? "bg-good" : "bg-bad") : "bg-accent"
            }`}
            style={{ left: `${panToPct(pan)}%` }}
          />
        </div>

        <div className="flex justify-between text-xs font-medium text-muted">
          <span>-100 (Lijevo)</span>
          <span>-50</span>
          <span>0 (Centar)</span>
          <span>+50</span>
          <span>+100 (Desno)</span>
        </div>

        <input
          type="range"
          min={-100}
          max={100}
          step={1}
          value={pan}
          disabled={locked || submitting}
          aria-label="Stereo panorama (-100 do +100)"
          onChange={(e) => setPan(Number(e.target.value))}
          className="h-2.5 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-50"
        />

        {!locked && (
          <Button
            className="w-full py-3.5 text-base"
            disabled={submitting}
            onClick={() => onSubmitAnswer({ answer: { pan } })}
          >
            Potvrdi poziciju ({formatPan(pan)})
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
              Ciljana pozicija:{" "}
              <strong className="tabular">{formatPan(evalData.targetPan ?? 0)}</strong> · Tvoj odgovor:{" "}
              <strong className="tabular">{formatPan(evalData.studentPan ?? pan)}</strong> · Odstupanje:{" "}
              <strong className="tabular">
                {evalData.error != null ? `${evalData.error > 0 ? "+" : ""}${evalData.error}` : ""}
              </strong>
            </p>
          </div>
          <Button
            ref={continueRef}
            className="w-full py-3.5 text-base"
            onClick={() => {
              if (!feedback.nextQuestion) {
                stop();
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
