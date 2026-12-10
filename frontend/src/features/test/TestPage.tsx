import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../api/client";
import { invalidateProgress, useAbandon, useAnswer, useSession, useSources, useStartSession, useTree } from "../../api/hooks";
import type { AnswerView, QuestionView, SessionResultView, SessionView, TreeResponse } from "../../api/types";
import { Button } from "../../components/Button";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { EqExerciseLayout } from "../../components/MnemonicCheatSheet";
import { QueryState } from "../../components/QueryState";
import { ScoreDot } from "../../components/ScoreDot";
import { Shell } from "../../components/Shell";
import { hasFrequencyIntro, musicalEqSourceSlugs } from "../intro/introFlow";
import { strings } from "../../lib/strings";
import { AdaptiveEqResultCard } from "./AdaptiveEqResultCard";
import { CompressionMatchQuestion } from "./CompressionMatchQuestion";
import { DiscreteChoiceQuestion } from "./DiscreteChoiceQuestion";
import { EqFrequencySweepQuestion } from "./EqFrequencySweepQuestion";
import { EqMatchQuestion } from "./EqMatchQuestion";
import type { QuestionRendererProps } from "./ExerciseRendererProps";
import { GainDifferenceQuestion } from "./GainDifferenceQuestion";
import { RoughMixQuestion } from "./RoughMixQuestion";
import { StereoPanQuestion } from "./StereoPanQuestion";

export function TestPage() {
  const { moduleSlug = "", sourceSlug = "", levelId, sessionId } = useParams();
  const navigate = useNavigate();
  const start = useStartSession();
  const started = useRef(false);

  useEffect(() => {
    if (sessionId || !levelId || started.current) {
      return;
    }
    started.current = true;
    start.mutate(
      { moduleSlug, sourceSlug, levelId },
      { onSuccess: (session) => navigate(`/sessions/${session.sessionId}`, { replace: true }) }
    );
  }, [levelId, moduleSlug, navigate, sessionId, sourceSlug, start]);

  if (!sessionId) {
    return (
      <Shell>
        <QueryState
          isPending={start.isPending || !start.isError}
          error={start.error ? new Error(startErrorMessage(start.error)) : null}
          onRetry={() => {
            started.current = true;
            start.mutate(
              { moduleSlug, sourceSlug, levelId: levelId ?? "" },
              { onSuccess: (session) => navigate(`/sessions/${session.sessionId}`, { replace: true }) }
            );
          }}
        >
          <p className="text-muted">{strings.loading}</p>
        </QueryState>
      </Shell>
    );
  }

  return <ActiveSession sessionId={sessionId} />;
}

function ActiveSession({ sessionId }: { sessionId: string }) {
  const session = useSession(sessionId);
  const abandon = useAbandon(sessionId);
  const navigate = useNavigate();

  return (
    <Shell>
      <QueryState isPending={session.isPending} error={session.error} onRetry={() => void session.refetch()}>
        {session.data && (
          <SessionBody
            session={session.data}
            onAbandon={() => {
              abandon.mutate(undefined, {
                onSuccess: () => {
                  navigate(sourcePath(session.data, session.data.level.segmentKey === "intro"));
                }
              });
            }}
          />
        )}
      </QueryState>
    </Shell>
  );
}

function SessionBody({ session, onAbandon }: { session: SessionView; onAbandon: () => void }) {
  if (session.result) {
    return <ResultBlock session={session} result={session.result} />;
  }

  if (!session.currentQuestion) {
    return <p className="text-muted">{strings.error}</p>;
  }

  return <TestSessionShell session={session} initial={session.currentQuestion} onAbandon={onAbandon} />;
}

function TestSessionShell({
  session,
  initial,
  onAbandon
}: {
  session: SessionView;
  initial: QuestionView;
  onAbandon: () => void;
}) {
  const answer = useAnswer(session.sessionId);
  const queryClient = useQueryClient();
  const [question, setQuestion] = useState(initial);
  const [feedback, setFeedback] = useState<AnswerView | null>(null);
  const [correctSoFar, setCorrectSoFar] = useState(session.correctSoFar ?? 0);
  const [showResult, setShowResult] = useState(false);
  const [confirmAbandon, setConfirmAbandon] = useState(false);
  const continueRef = useRef<HTMLButtonElement>(null);

  function submitAnswer(payload: { answerKey?: string; answer?: unknown }) {
    if (feedback || answer.isPending) {
      return;
    }
    answer.mutate(
      { index: question.questionIndex, ...payload },
      {
        onSuccess: (data) => {
          setFeedback(data);
          setCorrectSoFar(data.correctSoFar);
          if (data.result) {
            invalidateProgress(queryClient, session.module.slug, session.source.slug);
          }
        }
      }
    );
  }

  function handleContinue() {
    if (!feedback) {
      return;
    }
    if (feedback.nextQuestion) {
      setQuestion(feedback.nextQuestion);
      setFeedback(null);
      return;
    }
    setShowResult(true);
  }

  if (showResult && feedback?.result) {
    return <ResultBlock session={session} result={feedback.result} />;
  }

  const rendererProps: QuestionRendererProps = {
    session,
    question,
    feedback,
    submitting: answer.isPending,
    submitError: answer.error ? answer.error.message : null,
    onSubmitAnswer: submitAnswer,
    onContinue: handleContinue,
    continueRef,
    hotkeysDisabled: showResult || confirmAbandon
  };

  return (
    <EqExerciseLayout frequenciesHz={eqSheetFrequencies(session, question)}>
      <div className="mx-auto max-w-4xl">
        <div className="mb-2 flex items-start justify-between gap-4">
          <div>
            <p className="text-sm font-medium text-accent">
              {session.module.name}
              {session.source.slug !== "mixed" ? ` · ${session.source.name}` : ""}
              {" · "}
              {session.level.title}
            </p>
          </div>
          <button
            type="button"
            className="text-sm font-medium text-muted transition hover:text-bad"
            onClick={() => setConfirmAbandon(true)}
          >
            {strings.abandon}
          </button>
        </div>

        <p className="tabular text-sm font-medium text-muted">
          {strings.question} {question.questionIndex} {strings.of} {question.questionCount}
          {" · "}
          {correctSoFar} {strings.of} {question.questionCount}
        </p>
        <h2 className="mt-2 text-3xl font-semibold tracking-tight text-center">{question.prompt}</h2>

        <ExerciseQuestionRouter {...rendererProps} />

        <ConfirmDialog
          open={confirmAbandon}
          title={strings.abandonConfirmTitle}
          body={strings.abandonConfirm}
          cancelLabel={strings.abandonStay}
          confirmLabel={strings.abandon}
          onCancel={() => setConfirmAbandon(false)}
          onConfirm={() => {
            setConfirmAbandon(false);
            onAbandon();
          }}
        />
      </div>
    </EqExerciseLayout>
  );
}

function ExerciseQuestionRouter(props: QuestionRendererProps) {
  const exerciseType = props.question.exerciseType ?? props.session.level.exerciseType;
  switch (exerciseType) {
    case "EqBoostFrequency":
    case "EqCutFrequency":
      return <EqFrequencySweepQuestion {...props} />;
    case "StereoPan":
      return <StereoPanQuestion {...props} />;
    case "GainDifference":
      return <GainDifferenceQuestion {...props} />;
    case "EqMatch":
      return <EqMatchQuestion {...props} />;
    case "CompressionMatch":
      return <CompressionMatchQuestion {...props} />;
    case "RoughMixMemory":
      return <RoughMixQuestion {...props} />;
    default:
      return <DiscreteChoiceQuestion {...props} />;
  }
}

function ResultBlock({
  session,
  result
}: {
  session: SessionView;
  result: SessionResultView;
}) {
  const intro = session.level.segmentKey === "intro";
  const introA2 = intro && session.level.levelNumber === 2;
  const introB = intro && session.level.levelNumber === 3;
  const boost1Passed =
    result.passed
    && hasFrequencyIntro(session.module.slug, session.source.slug)
    && session.level.segmentKey === "boost"
    && session.level.levelNumber === 1;
  const tree = useTree(session.module.slug, session.source.slug);
  const sources = useSources(session.module.slug);
  const unlocked = unlockedLevels(
    result,
    session,
    tree.data,
    sources.data?.sources,
    introA2 ? { segment: "boost", levelNumber: 1 } : introB ? { segment: "boost", levelNumber: 2 } : null,
    introB
  );
  const nextPath = introA2 && unlocked[0]
    ? `/modules/${session.module.slug}/sources/${session.source.slug}/levels/${unlocked[0].levelId}`
    : sourcePath(session, (intro && !introB) || boost1Passed);
  const outcome = intro ? strings.introQuizDone : result.passed ? strings.passed : strings.failed;
  const nextLabel = introA2
    ? strings.continueToLevel1
    : introB
      ? strings.continueTests
      : intro
        ? strings.continueIntro
        : boost1Passed
          ? strings.continueFrequencyIntro
          : strings.backToTree;
  const introHint = introB ? strings.introQuizDoneHintB : introA2 ? strings.introQuizDoneHintA2 : strings.introQuizDoneHint;

  return (
    <div className="mx-auto max-w-4xl space-y-6">
      <div>
        <p className="text-sm font-medium text-accent">
          {session.module.name}
          {session.source.slug !== "mixed" ? ` · ${session.source.name}` : ""}
        </p>
        <h1 className="mt-1 text-3xl font-semibold tracking-tight">{session.level.title}</h1>
      </div>
      {result.adaptiveEq ? (
        <AdaptiveEqResultCard
          summary={result.adaptiveEq}
          correctAnswers={result.correctAnswers}
          questionCount={result.questionCount}
        />
      ) : (
        <div className="rounded-3xl border border-line/80 bg-panel p-8 shadow-[var(--surface-shine)]">
          <div className="flex items-center gap-6">
            <ScoreDot
              score={result.correctAnswers}
              total={result.questionCount}
              threshold={session.passThreshold}
              className="size-20"
            />
            <div>
              <p className="tabular text-5xl font-semibold tracking-tight">
                {result.correctAnswers} / {result.questionCount}
              </p>
              <p className={`mt-2 text-sm font-semibold ${intro || result.passed ? "text-good" : "text-bad"}`}>
                {outcome}
              </p>
              {intro && <p className="mt-2 text-sm text-muted">{introHint}</p>}
              {!intro && result.isFirstPass && <p className="mt-2 text-sm text-accent">{strings.firstPass}</p>}
            </div>
          </div>
        </div>
      )}
      {result.passed && (result.newlyUnlockedModules?.length ?? 0) > 0 && (
        <div className="space-y-2 rounded-2xl border border-accent/40 bg-accent/5 p-5">
          <h2 className="text-sm font-semibold text-accent">
            {(result.newlyUnlockedModules?.length ?? 0) === 1
              ? strings.unlockedModuleTitle
              : strings.unlockedModulesTitle}
          </h2>
          <div className="space-y-2">
            {result.newlyUnlockedModules?.map((mod) => (
              <Link
                key={mod.slug}
                to={`/modules/${mod.slug}`}
                className="flex items-center justify-between gap-3 rounded-xl border border-accent/30 bg-panel px-4 py-3 transition hover:border-accent hover:shadow-[var(--lift-row)]"
              >
                <span className="text-sm font-semibold tracking-tight">{mod.name}</span>
                <span className="text-xs font-semibold text-accent">{strings.openModule} →</span>
              </Link>
            ))}
          </div>
        </div>
      )}
      {result.passed && unlocked.length > 0 && (
        <div className="space-y-2">
          <h2 className="text-sm font-semibold text-muted">{strings.unlocked}</h2>
          {unlocked.map((level) => (
            <Link
              key={`${level.sourceSlug}-${level.levelId}`}
              to={`/modules/${session.module.slug}/sources/${level.sourceSlug}/levels/${level.levelId}`}
              className="block w-full rounded-xl border border-line bg-panel px-4 py-3 transition hover:border-accent/50 hover:shadow-[var(--lift-row)]"
            >
              <p className="text-sm font-semibold tracking-tight">
                {level.sourceSlug === "mixed" ? level.title : `${level.sourceName} - ${level.title}`}
              </p>
            </Link>
          ))}
        </div>
      )}
      <div className="space-y-3">
        <Link to={nextPath} className="block">
          <Button className="w-full py-3.5 text-base">{nextLabel}</Button>
        </Link>
        <Link
          to={`/modules/${session.module.slug}/sources/${session.source.slug}/test/${session.level.levelId}`}
          className="block"
        >
          <Button variant="ghost" className="w-full py-3.5 text-base">
            {strings.retryTest}
          </Button>
        </Link>
      </div>
    </div>
  );
}

function unlockedLevels(
  result: SessionResultView,
  session: SessionView,
  tree: TreeResponse | undefined,
  sources: { slug: string; name: string }[] | undefined,
  fallback: { segment: string; levelNumber: number } | null,
  introB: boolean
) {
  const fromResult = result.newlyUnlockedLevels
    .filter((level) => level.segmentKey !== "intro")
    .map((level) => ({
      levelId: level.levelId,
      title: level.title,
      sourceSlug: level.sourceSlug || session.source.slug,
      sourceName: level.sourceName || session.source.name
    }));

  const cards =
    fromResult.length > 0 || !fallback
      ? fromResult
      : fallbackCard(tree, fallback, session);

  if (!introB) {
    return cards;
  }

  const boost1 = tree?.segments.find((segment) => segment.key === "boost")?.levels.find((level) => level.levelNumber === 1);
  if (!boost1 || !sources) {
    return cards;
  }

  const extra = sources
    .filter((source) => (musicalEqSourceSlugs as readonly string[]).includes(source.slug))
    .filter((source) => !cards.some((card) => card.sourceSlug === source.slug && card.levelId === boost1.levelId))
    .map((source) => ({
      levelId: boost1.levelId,
      title: boost1.title,
      sourceSlug: source.slug,
      sourceName: source.name
    }));

  return [...cards, ...extra];
}

function fallbackCard(
  tree: TreeResponse | undefined,
  fallback: { segment: string; levelNumber: number },
  session: SessionView
) {
  const level = tree?.segments
    .find((segment) => segment.key === fallback.segment)
    ?.levels.find((item) => item.levelNumber === fallback.levelNumber);
  if (!level || level.status === "Locked") {
    return [];
  }

  return [
    {
      levelId: level.levelId,
      title: level.title,
      sourceSlug: session.source.slug,
      sourceName: session.source.name
    }
  ];
}

function eqSheetFrequencies(session: SessionView, question: QuestionView): number[] | null {
  if (!question.eq) {
    return null;
  }
  if (session.frequenciesHz?.length) {
    return session.frequenciesHz;
  }

  const fromOptions = [
    ...new Set(
      question.answerOptions
        .map((option) => Number.parseInt(option.key, 10))
        .filter((hz) => Number.isFinite(hz) && hz > 0)
    )
  ];
  return fromOptions.length > 0 ? fromOptions : null;
}

function sourcePath(session: SessionView, toIntro: boolean): string {
  const base = `/modules/${session.module.slug}/sources/${session.source.slug}`;
  return toIntro ? `${base}/intro` : base;
}

function startErrorMessage(error: unknown): string {
  if (error instanceof ApiError && error.problem?.type?.includes("source-locked")) {
    return strings.sourceLockedHint;
  }
  if (error instanceof ApiError && error.problem?.type?.includes("level-locked")) {
    return strings.lockedLevel;
  }
  return error instanceof Error ? error.message : strings.error;
}
