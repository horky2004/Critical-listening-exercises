import { useEffect, useState } from "react";
import { audioFailureMessage } from "../../audio/audioErrors";
import type { CompMatchListenMode } from "../../audio/CompressorWorkletEngine";
import { useCompressorWorklet } from "../../audio/useCompressorWorklet";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { strings } from "../../lib/strings";
import { EqListenBar } from "../listen/EqListenBar";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

export function CompressionMatchQuestion({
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
    lockedParams?: string[];
    allowedRatios?: number[];
    allowedAttackMs?: number[];
    allowedReleaseMs?: number[];
    fixedRatio?: number;
    fixedAttackMs?: number;
    fixedReleaseMs?: number;
    fixedThresholdDb?: number;
    fixedKneeDb?: number;
  };

  const lockedSet = new Set((payload.lockedParams ?? []).map((p) => p.toLowerCase()));
  const allowedRatios = payload.allowedRatios ?? [2, 4, 8];
  const allowedAttackMs = payload.allowedAttackMs ?? [1, 10, 30];
  const allowedReleaseMs = payload.allowedReleaseMs ?? [50, 150, 300];
  const fixedRatio = payload.fixedRatio ?? allowedRatios[0];
  const fixedAttackMs = payload.fixedAttackMs ?? allowedAttackMs[0];
  const fixedReleaseMs = payload.fixedReleaseMs ?? allowedReleaseMs[0];
  const fixedThresholdDb = payload.fixedThresholdDb ?? -18;
  const fixedKneeDb = payload.fixedKneeDb ?? 3;

  const ratioLocked = lockedSet.has("ratio");
  const attackLocked = lockedSet.has("attack");
  const releaseLocked = lockedSet.has("release");

  const targetDsp = (question.clientDsp ?? {}) as {
    ratio?: number;
    attackMs?: number;
    releaseMs?: number;
    thresholdDb?: number;
    kneeDb?: number;
  };
  const targetCompParams = {
    ratio: targetDsp.ratio ?? fixedRatio,
    attackMs: targetDsp.attackMs ?? fixedAttackMs,
    releaseMs: targetDsp.releaseMs ?? fixedReleaseMs,
    thresholdDb: targetDsp.thresholdDb ?? fixedThresholdDb,
    kneeDb: targetDsp.kneeDb ?? fixedKneeDb,
    outputGainDb: 0
  };

  const engine = useCompressorWorklet();
  const [ratio, setRatio] = useState(ratioLocked ? fixedRatio : allowedRatios[0]);
  const [attackMs, setAttackMs] = useState(attackLocked ? fixedAttackMs : allowedAttackMs[0]);
  const [releaseMs, setReleaseMs] = useState(releaseLocked ? fixedReleaseMs : allowedReleaseMs[0]);
  const [outputGainDb, setOutputGainDb] = useState(0);
  const [thresholdDb, setThresholdDb] = useState(fixedThresholdDb);
  const [grDb, setGrDb] = useState(0);
  const [mode, setMode] = useState<CompMatchListenMode>("target");
  const [playing, setPlaying] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    target?: { ratio: number; attackMs: number; releaseMs: number; thresholdDb: number; kneeDb: number };
    student?: { ratio: number; attackMs: number; releaseMs: number; outputGainDb: number };
    paramResults?: { ratio: boolean; attack: boolean; release: boolean };
  } | null;

  useEffect(() => {
    setRatio(ratioLocked ? fixedRatio : allowedRatios[0]);
    setAttackMs(attackLocked ? fixedAttackMs : allowedAttackMs[0]);
    setReleaseMs(releaseLocked ? fixedReleaseMs : allowedReleaseMs[0]);
    setOutputGainDb(0);
    setThresholdDb(fixedThresholdDb);
    setMode("target");
  }, [question.questionIndex]);

  useEffect(() => {
    const applied = engine.setParams({
      ratio,
      attackMs,
      releaseMs,
      thresholdDb: 0,
      kneeDb: fixedKneeDb,
      outputGainDb
    });
    setThresholdDb(applied.thresholdDb);
  }, [engine, ratio, attackMs, releaseMs, fixedKneeDb, outputGainDb, audioReady]);

  useEffect(() => {
    engine.setGrListener((val) => setGrDb(val));
    return () => engine.setGrListener(null);
  }, [engine]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    engine.setTargetParams(targetCompParams);
    void engine
      .load(question.audio.url)
      .then(() => {
        if (!cancelled) {
          engine.setTargetParams(targetCompParams);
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
  }, [
    engine,
    question.questionIndex,
    question.audio.url,
    targetCompParams.ratio,
    targetCompParams.attackMs,
    targetCompParams.releaseMs,
    targetCompParams.thresholdDb,
    targetCompParams.kneeDb
  ]);

  function selectMode(next: CompMatchListenMode) {
    setMode(next);
    engine.setMode(next);
  }

  function play() {
    if (!audioReady) {
      return;
    }
    engine.setTargetParams(targetCompParams);
    engine.setParams({
      ratio,
      attackMs,
      releaseMs,
      thresholdDb: 0,
      kneeDb: fixedKneeDb,
      outputGainDb
    });
    engine.setMode(mode);
    engine.setVolume(volume);
    void engine
      .play()
      .then(() => setPlaying(true))
      .catch((cause) => setAudioError(audioFailureMessage(cause)));
  }

  function stop() {
    engine.stop();
    setPlaying(false);
  }

  useListenHotkeys({
    enabled: audioReady && !hotkeysDisabled,
    onTogglePlay: () => (playing ? stop() : play()),
    onToggleCompare: () => selectMode(mode === "target" ? "student" : "target"),
    advanceTarget: continueRef
  });

  const grPct = Math.min(100, (Math.abs(grDb) / 24) * 100);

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
            engine.setVolume(next);
          }}
        />
        <div
          role="group"
          aria-label="Odabir signala za usporedbu"
          className="grid grid-cols-2 gap-2 rounded-2xl border border-line bg-panel p-1.5"
        >
          {(
            [
              ["target", "Ciljni zvuk (Target)"],
              ["student", "Moj kompresor"]
            ] as const
          ).map(([key, label]) => (
            <button
              key={key}
              type="button"
              disabled={!audioReady}
              onClick={() => selectMode(key)}
              className={`rounded-xl px-3 py-2 text-sm font-semibold transition ${
                mode === key
                  ? "bg-accent text-white shadow-sm"
                  : "text-muted hover:text-ink"
              }`}
            >
              {label}
            </button>
          ))}
        </div>
        <p className="text-center text-xs text-muted">
          Prag <strong className="tabular text-ink">{thresholdDb.toFixed(1)} dB</strong> (~10 dB GR) · Knee{" "}
          <strong className="tabular text-ink">{fixedKneeDb} dB</strong> · Tipke:{" "}
          <kbd className="rounded bg-panel-2 px-1.5 py-0.5 font-mono">Space</kbd> /{" "}
          <kbd className="rounded bg-panel-2 px-1.5 py-0.5 font-mono">C</kbd>
        </p>
      </div>

      <div className="mt-5 rounded-2xl border border-line bg-panel p-5 space-y-5">
        <div className="space-y-1.5">
          <div className="flex items-center justify-between text-xs text-muted">
            <span>Gain Reduction (Moj kompresor)</span>
            <span className="tabular font-medium text-ink">{grDb.toFixed(1)} dB</span>
          </div>
          <div className="h-2.5 w-full overflow-hidden rounded-full bg-panel-2 border border-line">
            <div
              className="h-full bg-accent transition-[width] duration-75"
              style={{ width: `${grPct}%` }}
            />
          </div>
        </div>

        <ParamSelector
          label="Ratio (Omjer)"
          locked={ratioLocked}
          disabled={locked || submitting}
          options={withSelected(allowedRatios, ratio).map((r) => ({ value: r, label: `${r}:1` }))}
          unit=":1"
          selected={ratio}
          targetValue={evalData?.target?.ratio}
          onSelect={setRatio}
        />

        <ParamSelector
          label="Attack (Napad)"
          locked={attackLocked}
          disabled={locked || submitting}
          options={withSelected(allowedAttackMs, attackMs).map((a) => ({ value: a, label: `${a} ms` }))}
          unit=" ms"
          selected={attackMs}
          targetValue={evalData?.target?.attackMs}
          onSelect={setAttackMs}
        />

        <ParamSelector
          label="Release (Opuštanje)"
          locked={releaseLocked}
          disabled={locked || submitting}
          options={withSelected(allowedReleaseMs, releaseMs).map((r) => ({ value: r, label: `${r} ms` }))}
          unit=" ms"
          selected={releaseMs}
          targetValue={evalData?.target?.releaseMs}
          onSelect={setReleaseMs}
        />

        <div className="border-t border-line pt-4 space-y-2">
          <div className="flex items-baseline justify-between gap-2">
            <span className="text-sm font-semibold text-ink">Output Gain (Usklađivanje glasnoće)</span>
            <span className="tabular text-sm font-semibold text-accent">
              {outputGainDb > 0 ? `+${outputGainDb.toFixed(1)}` : outputGainDb.toFixed(1)} dB
            </span>
          </div>
          <input
            type="range"
            min={-12}
            max={12}
            step={0.5}
            value={outputGainDb}
            disabled={submitting}
            aria-label="Output Gain (dB)"
            onChange={(e) => setOutputGainDb(Number(e.target.value))}
            className="h-2 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent"
          />
          <p className="text-xs text-muted">
            Izlazno pojačanje služi isključivo za izjednačavanje glasnoće pri A/B usporedbi i ne ocjenjuje se.
          </p>
        </div>

        {!locked && (
          <Button
            className="w-full py-3.5 text-base"
            disabled={submitting}
            onClick={() =>
              onSubmitAnswer({
                answer: { ratio, attackMs, releaseMs, outputGainDb }
              })
            }
          >
            Potvrdi postavke kompresora
          </Button>
        )}
      </div>

      {feedback && evalData?.target && (
        <div className="mt-6 space-y-4">
          <div
            className={`rounded-2xl border p-5 space-y-2 ${
              feedback.isCorrect
                ? "border-good bg-good/12 text-good"
                : "border-bad bg-bad/12 text-bad"
            }`}
          >
            <p className="text-lg font-semibold">
              {feedback.isCorrect ? strings.correct : strings.incorrect}
            </p>
            <p className="text-sm text-ink tabular">
              Cilj: <strong>{evalData.target.ratio}:1</strong> · Attack{" "}
              <strong>{evalData.target.attackMs} ms</strong> · Release{" "}
              <strong>{evalData.target.releaseMs} ms</strong>
            </p>
          </div>
          <Button
            ref={continueRef}
            className="w-full py-3.5 text-base"
            onClick={() => {
              if (!feedback.nextQuestion) {
                stop();
              } else {
                selectMode("target");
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

function withSelected(options: number[], selected: number): number[] {
  if (options.includes(selected)) {
    return options;
  }
  return [...options, selected].sort((a, b) => a - b);
}

function ParamSelector({
  label,
  locked,
  disabled,
  options,
  unit,
  selected,
  targetValue,
  onSelect
}: {
  label: string;
  locked: boolean;
  disabled: boolean;
  options: { value: number; label: string }[];
  unit: string;
  selected: number;
  targetValue?: number;
  onSelect: (value: number) => void;
}) {
  return (
    <div className="space-y-2">
      <div className="flex items-center justify-between gap-2">
        <span className="text-sm font-semibold text-ink">{label}</span>
        {locked && (
          <span className="rounded-full border border-line bg-panel-2 px-2.5 py-0.5 text-xs font-medium text-muted">
            Zaključano ({options.find((o) => o.value === selected)?.label ?? `${selected}${unit}`})
          </span>
        )}
      </div>
      <div className="flex flex-wrap gap-2">
        {options.map((opt) => {
          const isSelected = selected === opt.value;
          const isTarget = targetValue != null && targetValue === opt.value;
          return (
            <button
              key={opt.value}
              type="button"
              disabled={locked || disabled}
              onClick={() => onSelect(opt.value)}
              className={`tabular rounded-xl border px-3.5 py-2 text-sm font-semibold transition ${
                isTarget && !locked
                  ? "border-good bg-good/15 text-good"
                  : isSelected && locked
                    ? "border-accent/40 bg-[color-mix(in_srgb,var(--color-accent)_18%,var(--color-panel-2))] text-accent"
                    : isSelected
                      ? "border-accent bg-accent text-white"
                      : "border-line bg-panel-2 text-ink hover:border-accent/50"
              } disabled:cursor-not-allowed ${isSelected ? "" : "disabled:opacity-60"}`}
            >
              {opt.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}
