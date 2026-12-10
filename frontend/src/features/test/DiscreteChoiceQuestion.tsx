import { useEffect, useState } from "react";
import { audioFailureMessage } from "../../audio/audioErrors";
import { useClientDspPlayer } from "../../audio/useClientDspPlayer";
import { useClipPlayer } from "../../audio/useClipPlayer";
import { useEqEngine } from "../../audio/useEqEngine";
import { useListenHotkeys } from "../../audio/useListenHotkeys";
import { useListenVolume } from "../../audio/useListenVolume";
import { Button } from "../../components/Button";
import { EqListenBar } from "../listen/EqListenBar";
import { EqMoveGraph } from "../listen/EqMoveGraph";
import { SignalCompare } from "../listen/SignalCompare";
import { strings } from "../../lib/strings";
import type { QuestionRendererProps } from "./ExerciseRendererProps";

export function DiscreteChoiceQuestion({
  question,
  feedback,
  submitting,
  submitError,
  onSubmitAnswer,
  onContinue,
  continueRef,
  hotkeysDisabled
}: QuestionRendererProps) {
  const [picked, setPicked] = useState<string | null>(null);
  const engine = useEqEngine();
  const clip = useClipPlayer();
  const dsp = useClientDspPlayer();
  const [playing, setPlaying] = useState(false);
  const [source, setSource] = useState(false);
  const [audioReady, setAudioReady] = useState(false);
  const [audioError, setAudioError] = useState<string | null>(null);
  const [volume, setVolume] = useListenVolume();

  const locked = Boolean(feedback);
  const isEq = Boolean(question.eq);
  const isAdaptiveEq = question.exerciseType === "AdaptiveEq";
  const adaptivePayload = (question.promptPayload ?? {}) as {
    direction?: "boost" | "cut" | "combined";
    magnitudeDb?: number;
    consecutiveCorrect?: number;
  };
  const adaptiveGainLabel =
    adaptivePayload.magnitudeDb != null
      ? adaptivePayload.direction === "boost"
        ? `+${adaptivePayload.magnitudeDb} dB`
        : adaptivePayload.direction === "cut"
          ? `-${adaptivePayload.magnitudeDb} dB`
          : `±${adaptivePayload.magnitudeDb} dB`
      : null;
  const adaptiveStreak = adaptivePayload.consecutiveCorrect ?? 0;
  const isDelay = !isEq && question.exerciseType === "DelayTimeChoice" && Boolean(question.clientDsp);
  const hasCompare = isEq || isDelay;
  const delayDsp = (question.clientDsp ?? {}) as {
    targetDelayMs?: number;
    feedback?: number;
    wetMix?: number;
    lowPassHz?: number | null;
  };

  useEffect(() => {
    setPicked(null);
    setSource(false);
  }, [question.questionIndex]);

  useEffect(() => {
    let cancelled = false;
    setAudioReady(false);
    setAudioError(null);
    setPlaying(false);
    if (isDelay) {
      dsp.setEffect({
        kind: "delay",
        delayMs: delayDsp.targetDelayMs ?? 150,
        feedback: delayDsp.feedback ?? 0,
        wetMix: delayDsp.wetMix ?? 0.4,
        lowPassHz: delayDsp.lowPassHz ?? null
      });
    }
    const load = isEq
      ? engine.load(question.audio.url).then(() => {
          if (!cancelled && question.eq) {
            engine.setBand(question.eq);
          }
        })
      : isDelay
        ? dsp.load(question.audio.url)
        : clip.load(question.audio.url);
    void load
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
  }, [
    clip,
    dsp,
    engine,
    isDelay,
    isEq,
    question.questionIndex,
    question.audio.url,
    delayDsp.targetDelayMs,
    delayDsp.feedback,
    delayDsp.wetMix,
    delayDsp.lowPassHz
  ]);

  useEffect(() => {
    if (question.eq) {
      engine.setBand(question.eq);
    }
  }, [engine, question.eq?.frequencyHz, question.eq?.gainDb, question.eq?.q]);

  function hearSource(next: boolean) {
    setSource(next);
    if (isEq) {
      engine.setBypass(next);
    } else if (isDelay) {
      dsp.setHearDry(next);
    }
  }

  function play() {
    if (!audioReady) {
      return;
    }
    if (question.eq) {
      engine.setBand(question.eq);
      engine.setVolume(volume);
      engine.setBypass(source);
      void engine
        .play()
        .then(() => setPlaying(true))
        .catch((cause) => setAudioError(audioFailureMessage(cause)));
      return;
    }
    if (isDelay) {
      dsp.setEffect({
        kind: "delay",
        delayMs: delayDsp.targetDelayMs ?? 150,
        feedback: delayDsp.feedback ?? 0,
        wetMix: delayDsp.wetMix ?? 0.4,
        lowPassHz: delayDsp.lowPassHz ?? null
      });
      dsp.setVolume(volume);
      dsp.setHearDry(source);
      void dsp
        .play()
        .then(() => setPlaying(true))
        .catch((cause) => setAudioError(audioFailureMessage(cause)));
      return;
    }
    clip.setVolume(volume);
    void clip
      .play()
      .then(() => setPlaying(true))
      .catch((cause) => setAudioError(audioFailureMessage(cause)));
  }

  function stop() {
    engine.stop();
    clip.stop();
    dsp.stop();
    setPlaying(false);
  }

  useListenHotkeys({
    enabled: audioReady && !hotkeysDisabled,
    onTogglePlay: () => (playing ? stop() : play()),
    onToggleCompare: hasCompare ? () => hearSource(!source) : undefined,
    advanceTarget: continueRef
  });

  function submit(answerKey: string) {
    if (locked || submitting) {
      return;
    }
    setPicked(answerKey);
    onSubmitAnswer({ answerKey });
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
            engine.setVolume(next);
            clip.setVolume(next);
            dsp.setVolume(next);
          }}
        />
        {hasCompare ? (
          <SignalCompare source={source} disabled={!audioReady} onSelect={hearSource} />
        ) : (
          <p className="text-center text-sm text-muted">{strings.listenShortcutsClip}</p>
        )}
        {isAdaptiveEq && adaptiveGainLabel && (
          <div className="flex flex-wrap items-center justify-between gap-2 rounded-2xl border border-line bg-panel px-4 py-2.5 text-xs sm:text-sm">
            <div className="flex items-center gap-2.5">
              <span className="text-muted">Trenutna promjena:</span>
              <strong className="tabular rounded-full border border-accent/35 bg-accent/12 px-2.5 py-0.5 font-semibold text-accent">
                {adaptiveGainLabel}
              </strong>
            </div>
            <div className="flex items-center gap-3 text-xs text-muted">
              <span className="inline-flex items-center gap-1.5">
                <span>Niz za teže:</span>
                <span className="inline-flex gap-1" aria-label={`${adaptiveStreak} od 2 točna zaredom`}>
                  <span
                    className={`inline-block size-2 rounded-full ${
                      adaptiveStreak >= 1 ? "bg-good" : "bg-line"
                    }`}
                  />
                  <span
                    className={`inline-block size-2 rounded-full ${
                      adaptiveStreak >= 2 ? "bg-good" : "bg-line"
                    }`}
                  />
                </span>
                <span className="tabular font-medium text-ink">{adaptiveStreak}/2</span>
              </span>
              <span className="hidden sm:inline">· 2 točna → dB pada · 1 netočan → dB raste</span>
            </div>
          </div>
        )}
      </div>

      <div className={`mt-6 grid grid-cols-2 gap-4 ${answerGridColumns(question.answerOptions.length)}`}>
        {question.answerOptions.map((option) => {
          const isCorrect = feedback?.correctAnswerKey === option.key;
          const isPicked = picked === option.key;
          const isWrongPick = Boolean(feedback && isPicked && !feedback.isCorrect);
          const verdict = isPicked && feedback
            ? feedback.isCorrect
              ? strings.correct
              : strings.incorrect
            : null;
          return (
            <button
              key={option.key}
              type="button"
              disabled={locked || submitting}
              onClick={() => submit(option.key)}
              className={`rounded-2xl border px-5 py-6 text-left transition duration-150 ${
                isCorrect
                  ? "border-good bg-good/12 text-good"
                  : isWrongPick
                    ? "border-bad bg-bad/12 text-bad"
                    : "border-line bg-panel hover:border-accent/40 hover:shadow-[var(--lift-answer)]"
              }`}
            >
              <span className="flex w-full items-baseline justify-between gap-3">
                <span className="text-xl font-semibold tracking-tight">{option.label}</span>
                {verdict && <span className="shrink-0 text-sm font-semibold">{verdict}</span>}
              </span>
            </button>
          );
        })}
      </div>

      {feedback && (
        <div className="mt-6 space-y-4">
          <Button
            ref={continueRef}
            className="w-full py-3.5 text-base"
            onClick={() => {
              if (!feedback.nextQuestion) {
                stop();
              } else {
                hearSource(false);
              }
              onContinue();
            }}
          >
            {feedback.nextQuestion ? strings.next : strings.finishTest}
          </Button>
          {question.eq && <EqMoveGraph band={question.eq} />}
        </div>
      )}

      {submitError && <p className="mt-4 text-sm text-bad">{submitError}</p>}
    </>
  );
}

function answerGridColumns(count: number): string {
  if (count <= 2) {
    return "";
  }
  if (count === 3) {
    return "sm:grid-cols-3";
  }
  return "sm:grid-cols-4";
}
