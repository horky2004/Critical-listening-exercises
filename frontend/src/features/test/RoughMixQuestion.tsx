import { useEffect, useMemo, useState } from "react";
import { useLockReference } from "../../api/hooks";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { useStemMixer } from "../../audio/useStemMixer";
import { Button } from "../../components/Button";
import { strings } from "../../lib/strings";
import { EqListenBar } from "../listen/EqListenBar";
import type { QuestionRendererProps } from "./ExerciseRendererProps";
import "./sslMixer.css";

const EMPTY_MUTED: ReadonlySet<string> = new Set();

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
  const stemsKey = stems.map((s) => `${s.role}:${s.url}`).join("|");

  const lockMutation = useLockReference(session.sessionId);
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

  // Ciljni balans dolazi iz clientDsp u Fazi 1, a nakon predaje odgovora iz evalData (Faza 3)
  const referenceGainsDb = useMemo(() => {
    if (evalData?.stems && evalData.stems.length > 0) {
      return Object.fromEntries(evalData.stems.map((s) => [s.role, s.targetGainDb]));
    }
    const dspStems = ((question.clientDsp ?? {}) as {
      stems?: { role: string; gainDb: number }[];
    }).stems;
    if (dspStems && dspStems.length > 0) {
      return Object.fromEntries(dspStems.map((s) => [s.role, s.gainDb]));
    }
    return Object.fromEntries(stems.map((s) => [s.role, 0]));
  }, [evalData?.stems, question.clientDsp, stemsKey]);

  const hearingReference = !referenceLocked || (locked && reviewSource === "reference");

  useEffect(() => {
    setReferenceLocked(Boolean(question.referenceLocked));
  }, [question.questionIndex, question.referenceLocked]);

  useEffect(() => {
    setGainsDb(Object.fromEntries(stems.map((s) => [s.role, 0])));
    setMuted(new Set());
    setSoloRole(null);
    setReviewSource("student");
    setLockError(null);
    mixer.stop(false);
    setPlaying(false);
  }, [question.questionIndex]);

  // Sva 3 koraka (referenca, miksanje, A/B usporedba) dijele iste 4 cacheirane stem trake.
  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    mixer.stop(false);

    void mixer
      .load(stems)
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
  }, [mixer, stemsKey]);

  useEffect(() => {
    if (hearingReference) {
      mixer.setGains(referenceGainsDb, EMPTY_MUTED, null);
    } else {
      mixer.setGains(gainsDb, muted, soloRole);
    }
  }, [mixer, hearingReference, referenceGainsDb, gainsDb, muted, soloRole]);

  function stopAll() {
    mixer.stop();
    setPlaying(false);
  }

  function playActive() {
    if (!audioReady) {
      return;
    }
    if (hearingReference) {
      mixer.setGains(referenceGainsDb, EMPTY_MUTED, null);
    } else {
      mixer.setGains(gainsDb, muted, soloRole);
    }
    mixer.setVolume(volume);
    void mixer
      .play()
      .then(() => setPlaying(true))
      .catch((cause) => setAudioError(audioFailureMessage(cause)));
  }

  function switchReviewSource(next: "student" | "reference") {
    setReviewSource(next);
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

          <div className="ssl-desk" role="group" aria-label="Miks pult, 4 kanala">
            <div className="ssl-desk-rail">
              {stems.map((stem, index) => {
                const db = gainsDb[stem.role] ?? 0;
                const isMuted = muted.has(stem.role);
                const isSolo = soloRole === stem.role;
                const stemEval = evalData?.stems?.find((s) => s.role === stem.role);
                const channel = String(index + 1).padStart(2, "0");

                return (
                  <div
                    key={stem.role}
                    className={`ssl-strip${isMuted ? " is-cut" : ""}`}
                  >
                    <div className="ssl-strip-index">CH {channel}</div>

                    <div className="ssl-buttons">
                      <button
                        type="button"
                        onClick={() => toggleMute(stem.role)}
                        aria-pressed={isMuted}
                        aria-label={`${stem.label} cut / mute`}
                        className="ssl-btn ssl-btn-cut"
                      >
                        CUT
                      </button>
                      <button
                        type="button"
                        onClick={() => setSoloRole(isSolo ? null : stem.role)}
                        aria-pressed={isSolo}
                        aria-label={`${stem.label} solo`}
                        className="ssl-btn ssl-btn-solo"
                      >
                        SOLO
                      </button>
                    </div>

                    <div className="ssl-fader-well">
                      <div className="ssl-scale" aria-hidden="true">
                        <span className="ssl-scale-max">
                          {maxGainDb > 0 ? `+${maxGainDb}` : maxGainDb}
                        </span>
                        {minGainDb < 0 && maxGainDb > 0 && (
                          <span
                            className="ssl-scale-zero"
                            style={{
                              top: `${((maxGainDb - 0) / (maxGainDb - minGainDb)) * 100}%`
                            }}
                          >
                            0
                          </span>
                        )}
                        <span className="ssl-scale-min">{minGainDb}</span>
                      </div>
                      <div
                        className="ssl-fader-slot"
                        onDoubleClick={() => {
                          if (locked || submitting) {
                            return;
                          }
                          setGainsDb((prev) => ({ ...prev, [stem.role]: 0 }));
                        }}
                      >
                        <input
                          type="range"
                          min={minGainDb}
                          max={maxGainDb}
                          step={0.5}
                          value={db}
                          disabled={locked || submitting}
                          aria-label={`${stem.label} razina (dB)`}
                          title="Dvostruki klik vraća na 0 dB"
                          onChange={(e) =>
                            setGainsDb((prev) => ({
                              ...prev,
                              [stem.role]: Number(e.target.value)
                            }))
                          }
                          className="ssl-fader"
                        />
                      </div>
                    </div>

                    <div className="ssl-readout tabular">{formatDb(db)}</div>
                    <div className="ssl-scribble">{stem.label}</div>

                    {stemEval && (
                      <p className="ssl-eval tabular">
                        Cilj: <strong>{formatDb(stemEval.targetGainDb)}</strong>
                        <br />
                        Odstupanje:{" "}
                        <strong
                          className={
                            Math.abs(stemEval.relativeErrorDb) <= toleranceRmsDb
                              ? "is-good"
                              : "is-bad"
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
