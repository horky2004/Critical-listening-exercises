import { useEffect, useState } from "react";
import { audioFailureMessage } from "../../audio/audioErrors";
import type { EqMatchListenMode } from "../../audio/MultiBandEqEngine";
import type { EqFilterSpec, EqFilterType } from "../../audio/peakingResponse";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { useMultiBandEq } from "../../audio/useMultiBandEq";
import { Button } from "../../components/Button";
import { formatGain, formatHz } from "../../lib/format";
import { strings } from "../../lib/strings";
import { EqListenBar } from "../listen/EqListenBar";
import { EqMatchResponseGraph } from "../listen/EqMatchResponseGraph";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

const FILTER_LABELS: Record<EqFilterType, string> = {
  peaking: "Bell (Peaking)",
  highpass: "High-Pass (HPF)",
  lowpass: "Low-Pass (LPF)",
  lowshelf: "Low Shelf",
  highshelf: "High Shelf"
};

function defaultFilterFor(type: EqFilterType, minHz: number, maxHz: number): EqFilterSpec {
  const clamp = (hz: number) => Math.round(Math.min(maxHz, Math.max(minHz, hz)));
  switch (type) {
    case "highpass":
      return { type, frequencyHz: clamp(120), gainDb: 0, q: 0.707 };
    case "lowpass":
      return { type, frequencyHz: clamp(5000), gainDb: 0, q: 0.707 };
    case "lowshelf":
      return { type, frequencyHz: clamp(180), gainDb: 0, q: 0.707 };
    case "highshelf":
      return { type, frequencyHz: clamp(4500), gainDb: 0, q: 0.707 };
    default:
      return { type: "peaking", frequencyHz: clamp(1000), gainDb: 0, q: 1.4 };
  }
}

export function EqMatchQuestion({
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
    allowedFilterTypes?: EqFilterType[];
    minActiveFilters?: number;
    maxActiveFilters?: number;
    minHz?: number;
    maxHz?: number;
    minGainDb?: number;
    maxGainDb?: number;
    minQ?: number;
    maxQ?: number;
    toleranceRmsDb?: number;
    referencePadDb?: number;
  };

  const allowedTypes: EqFilterType[] =
    payload.allowedFilterTypes && payload.allowedFilterTypes.length > 0
      ? payload.allowedFilterTypes
      : ["peaking"];
  const maxActiveFilters = payload.maxActiveFilters ?? 3;
  const minHz = payload.minHz ?? 40;
  const maxHz = payload.maxHz ?? 16000;
  const minGainDb = payload.minGainDb ?? -12;
  const maxGainDb = payload.maxGainDb ?? 12;
  const minQ = payload.minQ ?? 0.5;
  const maxQ = payload.maxQ ?? 4.0;
  const toleranceRmsDb = payload.toleranceRmsDb ?? 1.5;
  const referencePadDb = payload.referencePadDb ?? -6.0;
  const targetFilters = ((question.clientDsp ?? {}) as { filters?: EqFilterSpec[] }).filters ?? [];

  const engine = useMultiBandEq();
  const [filters, setFilters] = useState<EqFilterSpec[]>(() => [
    defaultFilterFor(allowedTypes[0], minHz, maxHz)
  ]);
  const [activeBand, setActiveBand] = useState(0);
  const [mode, setMode] = useState<EqMatchListenMode>("target");
  const [playing, setPlaying] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    rmsDb?: number;
    toleranceRmsDb?: number;
    maxDeviationHz?: number;
    maxDeviationDb?: number;
    targetFilters?: EqFilterSpec[];
    studentFilters?: EqFilterSpec[];
  } | null;

  useEffect(() => {
    const initial = [defaultFilterFor(allowedTypes[0], minHz, maxHz)];
    setFilters(initial);
    setActiveBand(0);
    setMode("target");
    engine.setFilters(initial);
  }, [question.questionIndex]);

  useEffect(() => {
    engine.setFilters(filters);
  }, [engine, filters]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    engine.setTargetFilters(targetFilters);
    engine.setDryTrimDb(referencePadDb);
    void engine
      .load(question.audio.url)
      .then(() => {
        if (!cancelled) {
          engine.setTargetFilters(targetFilters);
          engine.setFilters(filters);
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
  }, [engine, question.questionIndex, question.audio.url, referencePadDb]);

  function selectMode(next: EqMatchListenMode) {
    setMode(next);
    engine.setMode(next);
  }

  function play() {
    if (!audioReady) {
      return;
    }
    engine.setDryTrimDb(referencePadDb);
    engine.setTargetFilters(targetFilters);
    engine.setFilters(filters);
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

  function updateBand(index: number, patch: Partial<EqFilterSpec>) {
    setFilters((prev) =>
      prev.map((band, i) => {
        if (i !== index) {
          return band;
        }
        const next = { ...band, ...patch };
        if (next.type === "highpass" || next.type === "lowpass") {
          next.gainDb = 0;
        }
        return next;
      })
    );
  }

  function addBand() {
    if (filters.length >= maxActiveFilters) {
      return;
    }
    const nextType = allowedTypes[filters.length % allowedTypes.length];
    setFilters((prev) => [...prev, defaultFilterFor(nextType, minHz, maxHz)]);
    setActiveBand(filters.length);
  }

  function removeBand(index: number) {
    if (filters.length <= 1) {
      return;
    }
    setFilters((prev) => prev.filter((_, i) => i !== index));
    setActiveBand((prev) => {
      if (prev === index) {
        return Math.max(0, index - 1);
      }
      return prev > index ? prev - 1 : prev;
    });
  }

  const logMin = Math.log10(minHz);
  const logMax = Math.log10(maxHz);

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
              ["target", "Procesirani zvuk"],
              ["student", "Moj EQ"]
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
          Tipke: <kbd className="rounded bg-panel-2 px-1.5 py-0.5 font-mono">Space</kbd> pokreni/zaustavi ·{" "}
          <kbd className="rounded bg-panel-2 px-1.5 py-0.5 font-mono">Tab</kbd> prebaci Procesirani / Moj EQ ·
          Tolerancija: ≤ {toleranceRmsDb} dB RMS
        </p>
      </div>

      <div className="mt-5">
        <EqMatchResponseGraph
          studentFilters={filters}
          targetFilters={evalData?.targetFilters}
          maxDeviationHz={evalData?.maxDeviationHz}
          interactive
          locked={locked || submitting}
          activeIndex={activeBand}
          minHz={minHz}
          maxHz={maxHz}
          minGainDb={minGainDb}
          maxGainDb={maxGainDb}
          minQ={minQ}
          maxQ={maxQ}
          onActiveIndexChange={setActiveBand}
          onChangeFilter={updateBand}
        />
      </div>

      <div className="mt-5 space-y-3">
        {filters.map((band, index) => {
          const isPass = band.type === "highpass" || band.type === "lowpass";
          const isShelf = band.type === "lowshelf" || band.type === "highshelf";
          const sliderPos = (Math.log10(Math.min(maxHz, Math.max(minHz, band.frequencyHz))) - logMin) / (logMax - logMin);

          return (
            <div
              key={index}
              className={`rounded-2xl border bg-panel p-4 space-y-3 ${
                index === activeBand ? "border-accent" : "border-line"
              }`}
              onPointerDown={() => setActiveBand(index)}
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <span className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
                    Pojas {index + 1}
                  </span>
                  <select
                    value={band.type}
                    disabled={locked || submitting || allowedTypes.length <= 1}
                    aria-label={`Tip filtra za pojas ${index + 1}`}
                    onChange={(e) => {
                      const nextType = e.target.value as EqFilterType;
                      updateBand(index, {
                        type: nextType,
                        gainDb: nextType === "highpass" || nextType === "lowpass" ? 0 : band.gainDb,
                        q: nextType === "peaking" ? band.q : 0.707
                      });
                    }}
                    className="rounded-lg border border-line bg-panel-2 px-2.5 py-1 text-sm font-medium text-ink disabled:opacity-60"
                  >
                    {allowedTypes.map((t) => (
                      <option key={t} value={t}>
                        {FILTER_LABELS[t]}
                      </option>
                    ))}
                  </select>
                </div>

                {!locked && filters.length > 1 && (
                  <button
                    type="button"
                    onClick={() => removeBand(index)}
                    className="text-xs font-medium text-muted hover:text-bad"
                  >
                    Ukloni pojas
                  </button>
                )}
              </div>

              <div className="grid gap-4 sm:grid-cols-3">
                <label className="space-y-1.5 text-xs">
                  <span className="flex justify-between text-muted">
                    <span>Frekvencija</span>
                    <strong className="tabular text-ink">{formatHz(band.frequencyHz)}</strong>
                  </span>
                  <input
                    type="range"
                    min={0}
                    max={1000}
                    step={1}
                    value={Math.round(sliderPos * 1000)}
                    disabled={locked || submitting}
                    onChange={(e) => {
                      const t = Number(e.target.value) / 1000;
                      const hz = Math.round(10 ** (logMin + t * (logMax - logMin)));
                      updateBand(index, { frequencyHz: hz });
                    }}
                    className="h-2 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-50"
                  />
                </label>

                <label className="space-y-1.5 text-xs">
                  <span className="flex justify-between text-muted">
                    <span>Gain</span>
                    <strong className="tabular text-ink">
                      {isPass ? "N/A" : formatGain(band.gainDb)}
                    </strong>
                  </span>
                  <input
                    type="range"
                    min={minGainDb}
                    max={maxGainDb}
                    step={0.5}
                    value={band.gainDb}
                    disabled={locked || submitting || isPass}
                    onChange={(e) => updateBand(index, { gainDb: Number(e.target.value) })}
                    className="h-2 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-40"
                  />
                </label>

                <label className="space-y-1.5 text-xs">
                  <span className="flex justify-between text-muted">
                    <span>Q faktor</span>
                    <strong className="tabular text-ink">
                      {isShelf ? "Fiksno" : band.q.toFixed(2)}
                    </strong>
                  </span>
                  <input
                    type="range"
                    min={minQ}
                    max={maxQ}
                    step={0.05}
                    value={band.q}
                    disabled={locked || submitting || isShelf}
                    onChange={(e) => updateBand(index, { q: Number(e.target.value) })}
                    className="h-2 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-40"
                  />
                </label>
              </div>
            </div>
          );
        })}

        {!locked && (
          <div className="flex flex-wrap gap-3">
            {filters.length < maxActiveFilters && (
              <Button
                variant="ghost"
                disabled={submitting}
                onClick={addBand}
              >
                + Dodaj EQ pojas ({filters.length}/{maxActiveFilters})
              </Button>
            )}
            <Button
              className="flex-1 py-3.5 text-base"
              disabled={submitting}
              onClick={() => onSubmitAnswer({ answer: { filters } })}
            >
              Potvrdi EQ postavke
            </Button>
          </div>
        )}
      </div>

      {feedback && evalData && (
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
            <p className="text-sm text-ink">
              RMS odstupanje:{" "}
              <strong className="tabular">{evalData.rmsDb?.toFixed(2)} dB</strong> (dopušteno ≤{" "}
              <strong className="tabular">{evalData.toleranceRmsDb} dB</strong>) · Najveće odstupanje:{" "}
              <strong className="tabular">
                {evalData.maxDeviationDb != null ? formatGain(evalData.maxDeviationDb) : ""}
              </strong>{" "}
              na <strong className="tabular">{evalData.maxDeviationHz != null ? formatHz(evalData.maxDeviationHz) : ""}</strong>
            </p>
            {evalData.targetFilters && evalData.targetFilters.length > 0 && (
              <div className="pt-1 text-xs text-ink">
                <p className="font-semibold text-muted">Ciljni filtri:</p>
                <ul className="mt-1 space-y-0.5">
                  {evalData.targetFilters.map((tf, i) => (
                    <li key={i} className="tabular">
                      {FILTER_LABELS[tf.type] ?? tf.type} · {formatHz(tf.frequencyHz)}
                      {tf.type !== "highpass" && tf.type !== "lowpass" ? ` · ${formatGain(tf.gainDb)}` : ""}
                      {tf.type === "peaking" ? ` · Q ${tf.q.toFixed(2)}` : ""}
                    </li>
                  ))}
                </ul>
              </div>
            )}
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
