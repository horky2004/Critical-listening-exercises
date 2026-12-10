import { useEffect, useRef, useState } from "react";
import { playAnswerCue } from "../../audio/answerCue";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClientDspPlayer } from "../../audio/useClientDspPlayer";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { EqListenBar } from "../listen/EqListenBar";
import { formatPan, StereoFieldGraph } from "../listen/StereoFieldGraph";
import { strings } from "../../lib/strings";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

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
  const [hoverPan, setHoverPan] = useState<number | null>(null);
  const [selectedPan, setSelectedPan] = useState<number | null>(null);
  const pickedRef = useRef(false);
  const cuePlayedForRef = useRef<number | null>(null);
  const [playing, setPlaying] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();
  const [seenQuestionIndex, setSeenQuestionIndex] = useState(question.questionIndex);
  if (seenQuestionIndex !== question.questionIndex) {
    setSeenQuestionIndex(question.questionIndex);
    setHoverPan(null);
    setSelectedPan(null);
    pickedRef.current = false;
    cuePlayedForRef.current = null;
  }

  const locked = Boolean(feedback);
  const evalData = (feedback?.evaluation ?? null) as {
    studentPan?: number;
    targetPan?: number;
    error?: number;
    tolerancePan?: number;
  } | null;
  const displayPan = locked ? (evalData?.studentPan ?? selectedPan) : hoverPan;

  useEffect(() => {
    setHoverPan(null);
    setSelectedPan(null);
    pickedRef.current = false;
    cuePlayedForRef.current = null;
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

  function pickPan(value: number) {
    if (locked || submitting || pickedRef.current) {
      return;
    }
    pickedRef.current = true;
    setSelectedPan(value);
    onSubmitAnswer({ answer: { pan: value } });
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
        <p className="text-center text-sm text-muted">{strings.listenShortcutsClip}</p>
      </div>

      <div className="mt-6 space-y-4">
        <div className="flex flex-wrap items-baseline justify-between gap-2 px-1">
          <div>
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-muted">
              {locked ? "Odabrana stereo pozicija" : "Pozicija na kursoru"}
            </p>
            <p className={`tabular mt-1 text-3xl font-semibold tracking-tight ${locked ? "text-warn" : "text-accent"}`}>
              {displayPan != null ? formatPan(displayPan) : "—"}
            </p>
          </div>
          <p className="text-xs text-muted">
            Skala: -100 (Hard L) do +100 (Hard R) · Tolerancija: ±{tolerancePan}
            {!locked ? " · Klikni na graf za odgovor" : ""}
          </p>
        </div>

        <StereoFieldGraph
          hoverPan={locked || submitting ? null : hoverPan}
          studentPan={locked ? (evalData?.studentPan ?? selectedPan) : null}
          targetPan={locked ? (evalData?.targetPan ?? null) : null}
          tolerancePan={tolerancePan}
          locked={locked}
          isCorrect={feedback?.isCorrect}
          onHoverPan={setHoverPan}
          onPickPan={pickPan}
        />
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
              <strong className="tabular text-warn">{formatPan(evalData.studentPan ?? selectedPan ?? 0)}</strong> ·
              Odstupanje:{" "}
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
