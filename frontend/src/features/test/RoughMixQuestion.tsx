import { useEffect, useState } from "react";
import { useLockReference } from "../../api/hooks";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClipPlayer } from "../../audio/useClipPlayer";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { useStemMixer } from "../../audio/useStemMixer";
import { Button } from "../../components/Button";
import { strings } from "../../lib/strings";
import { EqListenBar } from "../listen/EqListenBar";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

function formatDb(value: number): string {
  const fixed = Number(value.toFixed(1));
  if (fixed === 0) {
    return "0.0 dB";
  }
  return fixed > 0 ? `+${fixed.toFixed(1)} dB` : `${fixed.toFixed(1)} dB`;
}

export function RoughMixQuestion({
  session,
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
    minGainDb?: number;
    maxGainDb?: number;
    toleranceRmsDb?: number;
  };
  const minGainDb = payload.minGainDb ?? -18;
  const maxGainDb = payload.maxGainDb ?? 6;
  const toleranceRmsDb = payload.toleranceRmsDb ?? 2.0;
  const stems = question.stemAudios ?? [];

  const lockMutation = useLockReference(session.sessionId);
  const refClip = useClipPlayer();
  const mixer = useStemMixer();

  const [referenceLocked, setReferenceLocked] = useState(Boolean(question.referenceLocked));
  const [gainsDb, setGainsDb] = useState<Record<string, number>>(() =>
    Object.fromEntries(stems.map((s) => [s.role, 0]))
  );
  const [muted, setMuted] = useState<Set<string>>(() => new Set());
  const [soloRole, setSoloRole] = useState<string | null>(null);
  const [reviewSource, setReviewSource] = useState<"student" | "reference">("student");

  const [playing, setPlaying] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [lockError, setLockError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    relativeRmsDb?: number;
    toleranceRmsDb?: number;
    meanOffsetDb?: number;
    stems?: {
      role: string;
      label: string;
      targetGainDb: number;
      studentGainDb: number;
      relativeErrorDb: number;
    }[];
  } | null;

  useEffect(() => {
    setReferenceLocked(Boolean(question.referenceLocked));
  }, [question.questionIndex, question.referenceLocked]);

  useEffect(() => {
    setGainsDb(Object.fromEntries(stems.map((s) => [s.role, 0])));
    setMuted(new Set());
    setSoloRole(null);
    setReviewSource("student");
    setLockError(null);
  }, [question.questionIndex]);

  useEffect(() => {
    mixer.setGains(gainsDb, muted, soloRole);
  }, [mixer, gainsDb, muted, soloRole]);

  // Faza 1 (prije zaključavanja) učitava referentni miks;
  // Faza 2 (nakon zaključavanja) učitava 4 stema;
  // Faza 3 (nakon odgovora) ponovno dopušta i referentni miks i moj miks.
  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    refClip.stop(false);
    mixer.stop(false);

    const loadWork = !referenceLocked
      ? refClip.load(question.audio.url)
      : locked
        ? Promise.all([mixer.load(stems), refClip.load(question.audio.url)]).then(() => undefined)
        : mixer.load(stems);

    void loadWork
      .then(() => {
        if (!cancelled) {
          mixer.setGains(gainsDb, muted, soloRole);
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
  }, [question.questionIndex, question.audio.url, referenceLocked, locked]);

  function stopAll() {
    refClip.stop();
    mixer.stop();
    setPlaying(false);
  }

  function playActive() {
    if (!audioReady) {
      return;
    }
    if (!referenceLocked || (locked && reviewSource === "reference")) {
      mixer.stop(false);
      refClip.setVolume(volume);
      void refClip
        .play()
        .then(() => setPlaying(true))
        .catch((cause) => setAudioError(audioFailureMessage(cause)));
      return;
    }
    refClip.stop(false);
    mixer.setGains(gainsDb, muted, soloRole);
    mixer.setVolume(volume);
    void mixer
      .play()
      .then(() => setPlaying(true))
      .catch((cause) => setAudioError(audioFailureMessage(cause)));
  }

  function switchReviewSource(next: "student" | "reference") {
    setReviewSource(next);
    if (!playing || !locked) {
      return;
    }
    if (next === "reference") {
      mixer.stop(false);
      refClip.setVolume(volume);
      void refClip.play().catch((cause) => setAudioError(audioFailureMessage(cause)));
    } else {
      refClip.stop(false);
      mixer.setGains(gainsDb, muted, soloRole);
      mixer.setVolume(volume);
      void mixer.play().catch((cause) => setAudioError(audioFailureMessage(cause)));
    }
  }

  useListenHotkeys({
    enabled: audioReady && !hotkeysDisabled,
    onTogglePlay: () => (playing ? stopAll() : playActive()),
    onToggleCompare: locked
      ? () => switchReviewSource(reviewSource === "student" ? "reference" : "student")
      : undefined,
    advanceTarget: continueRef
  });

  async function handleLockReference() {
    setLockError(null);
    stopAll();
    try {
      await lockMutation.mutateAsync(question.questionIndex);
      setReferenceLocked(true);
    } catch {
      setLockError("Zaključavanje reference nije uspjelo. Pokušaj ponovno.");
    }
  }

  function toggleMute(role: string) {
    setMuted((prev) => {
      const next = new Set(prev);
      if (next.has(role)) {
        next.delete(role);
      } else {
        next.add(role);
      }
      return next;
    });
  }

  return (
    <>
      <div className="mt-5 space-y-3">
        <EqListenBar
          playing={playing}
          disabled={!audioReady}
          error={audioError}
          volume={volume}
          onPlay={playActive}
          onStop={stopAll}
          onVolumeChange={(next) => {
            setVolume(next);
            refClip.setVolume(next);
            mixer.setVolume(next);
          }}
        />

        {locked && (
          <div
            role="group"
            aria-label="Usporedba miksa nakon odgovora"
            className="grid grid-cols-2 gap-2 rounded-2xl border border-line bg-panel p-1.5"
          >
            <button
              type="button"
              disabled={!audioReady}
              onClick={() => switchReviewSource("student")}
              className={`rounded-xl px-3 py-2 text-sm font-semibold transition ${
                reviewSource === "student"
                  ? "bg-accent text-accent-ink shadow-sm"
                  : "text-muted hover:text-ink"
              }`}
            >
              Moj miks
            </button>
            <button
              type="button"
              disabled={!audioReady}
              onClick={() => switchReviewSource("reference")}
              className={`rounded-xl px-3 py-2 text-sm font-semibold transition ${
                reviewSource === "reference"
                  ? "bg-accent text-accent-ink shadow-sm"
                  : "text-muted hover:text-ink"
              }`}
            >
              Referentni miks (otključano)
            </button>
          </div>
        )}
      </div>

      {!referenceLocked && !locked ? (
        <div className="mt-6 rounded-2xl border border-line bg-panel p-6 space-y-4">
          <div className="space-y-1.5">
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-accent">
              Korak 1 od 2 · Slušanje reference
            </p>
            <h2 className="text-lg font-semibold text-ink">Zapamti balans referentnog miksa</h2>
            <p className="text-sm text-muted">
              Poslušaj referentni miks koliko god puta želiš i zapamti međusobni omjer glasnoće 4
              trake (Bubnjevi, Gitare, Bas, Vokal). Kada kreneš s miksanjem, referentni miks će se
              zaključati do predaje odgovora.
            </p>
          </div>

          {lockError && <p className="text-sm text-bad">{lockError}</p>}

          <Button
            className="w-full py-3.5 text-base"
            disabled={lockMutation.isPending}
            onClick={() => void handleLockReference()}
          >
            {lockMutation.isPending
              ? "Zaključavanje reference..."
              : "Zaključaj referencu i kreni s miksanjem"}
          </Button>
        </div>
      ) : (
        <div className="mt-6 rounded-2xl border border-line bg-panel p-5 space-y-5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <p className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
                {locked ? "Rezultat rekonstrukcije" : "Korak 2 od 2 · Rekonstrukcija miksa"}
              </p>
              <p className="text-xs text-muted mt-0.5">
                Ocjenjuje se relativni balans između traka (tolerancija ≤ {toleranceRmsDb} dB RMS).
              </p>
            </div>
            {!locked && (
              <Button
                variant="ghost"
                disabled={submitting}
                onClick={() => {
                  setGainsDb(Object.fromEntries(stems.map((s) => [s.role, 0])));
                  setMuted(new Set());
                  setSoloRole(null);
                }}
              >
                Resetiraj (0 dB)
              </Button>
            )}
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            {stems.map((stem) => {
              const db = gainsDb[stem.role] ?? 0;
              const isMuted = muted.has(stem.role);
              const isSolo = soloRole === stem.role;
              const stemEval = evalData?.stems?.find((s) => s.role === stem.role);

              return (
                <div
                  key={stem.role}
                  className="rounded-xl border border-line bg-panel-2 p-4 space-y-3"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold text-ink">{stem.label}</span>
                    <div className="flex items-center gap-1.5">
                      <button
                        type="button"
                        onClick={() => toggleMute(stem.role)}
                        className={`rounded-md border px-2 py-0.5 text-xs font-semibold transition ${
                          isMuted
                            ? "border-bad bg-bad/15 text-bad"
                            : "border-line bg-panel text-muted hover:text-ink"
                        }`}
                      >
                        M
                      </button>
                      <button
                        type="button"
                        onClick={() => setSoloRole(isSolo ? null : stem.role)}
                        className={`rounded-md border px-2 py-0.5 text-xs font-semibold transition ${
                          isSolo
                            ? "border-accent bg-accent text-accent-ink"
                            : "border-line bg-panel text-muted hover:text-ink"
                        }`}
                      >
                        S
                      </button>
                    </div>
                  </div>

                  <div className="flex items-baseline justify-between text-xs text-muted">
                    <span>Razina</span>
                    <strong className="tabular text-base font-semibold text-accent">
                      {formatDb(db)}
                    </strong>
                  </div>

                  <input
                    type="range"
                    min={minGainDb}
                    max={maxGainDb}
                    step={0.5}
                    value={db}
                    disabled={locked || submitting}
                    aria-label={`${stem.label} razina (dB)`}
                    onChange={(e) =>
                      setGainsDb((prev) => ({ ...prev, [stem.role]: Number(e.target.value) }))
                    }
                    className="h-2.5 w-full cursor-pointer appearance-none rounded-full bg-line accent-accent disabled:opacity-50"
                  />

                  <div className="flex justify-between text-[11px] text-muted tabular">
                    <span>{minGainDb} dB</span>
                    <span>0 dB</span>
                    <span>+{maxGainDb} dB</span>
                  </div>

                  {stemEval && (
                    <p className="border-t border-line pt-2 text-xs text-ink tabular">
                      Cilj: <strong>{formatDb(stemEval.targetGainDb)}</strong> · Relativno odstupanje:{" "}
                      <strong
                        className={
                          Math.abs(stemEval.relativeErrorDb) <= toleranceRmsDb
                            ? "text-good"
                            : "text-bad"
                        }
                      >
                        {formatDb(stemEval.relativeErrorDb)}
                      </strong>
                    </p>
                  )}
                </div>
              );
            })}
          </div>

          {!locked && (
            <Button
              className="w-full py-3.5 text-base"
              disabled={submitting}
              onClick={() => onSubmitAnswer({ answer: { gainsDb } })}
            >
              Potvrdi miks
            </Button>
          )}
        </div>
      )}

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
              Relativna RMS pogreška:{" "}
              <strong className="tabular">{evalData.relativeRmsDb?.toFixed(2)} dB</strong> (dopušteno ≤{" "}
              <strong className="tabular">{evalData.toleranceRmsDb} dB</strong>) · Ukupni pomak glasnoće:{" "}
              <strong className="tabular">{formatDb(evalData.meanOffsetDb ?? 0)}</strong> (ne ocjenjuje se)
            </p>
          </div>
          <Button
            ref={continueRef}
            className="w-full py-3.5 text-base"
            onClick={() => {
              stopAll();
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
