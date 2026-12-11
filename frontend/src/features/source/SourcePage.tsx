import { Link, useParams } from "react-router-dom";
import {
  useAdaptiveEqLeaderboard,
  useIntro,
  useMe,
  useTree,
  useUpdateLeaderboardVisibility
} from "../../api/hooks";
import type { AdaptiveEqCategoryLeaderboard } from "../../api/types";
import { Button } from "../../components/Button";
import { QueryState } from "../../components/QueryState";
import { Shell } from "../../components/Shell";
import { strings } from "../../lib/strings";
import { introCta } from "../intro/introFlow";
import { ProgressionTree } from "./ProgressionTree";

const adaptiveVariantMeta: Record<string, { badge: string; sign: string; lead: string }> = {
  boost: {
    badge: "+12 dB → +0.5 dB",
    sign: "+",
    lead: "Samo pojačanja (boost) na ružičastom šumu. Prepoznaj pojačanu frekvenciju dok se razlika postupno smanjuje."
  },
  cut: {
    badge: "−12 dB → −0.5 dB",
    sign: "−",
    lead: "Samo gušenja (cut) na ružičastom šumu. Prepoznaj prigušenu frekvenciju dok se razlika postupno smanjuje."
  },
  combined: {
    badge: "±12 dB → ±0.5 dB",
    sign: "±",
    lead: "I pojačanja (boost) i gušenja (cut) na ružičastom šumu. U svakom pokušaju odredi promijenjenu frekvenciju."
  }
};

function formatDb(value: number): string {
  return value.toLocaleString("hr-HR", { maximumFractionDigits: 2 });
}

function formatBestThreshold(
  segmentKey: string,
  bestThresholdDb?: number | null,
  bestThresholdStatus?: "converged" | "floor" | "ceiling" | null
): string {
  const sign = adaptiveVariantMeta[segmentKey]?.sign ?? "±";
  if (bestThresholdStatus === "floor" && bestThresholdDb != null) {
    return `≤ ${sign}${formatDb(bestThresholdDb)} dB`;
  }
  if (bestThresholdDb != null) {
    return `${sign}${formatDb(bestThresholdDb)} dB`;
  }
  if (bestThresholdStatus === "ceiling") {
    return `> ${sign}12 dB`;
  }
  return "—";
}

function AdaptiveLeaderboardBox({
  segmentKey,
  cohortName,
  category
}: {
  segmentKey: string;
  cohortName: string | null;
  category: AdaptiveEqCategoryLeaderboard | undefined;
}) {
  if (!category) {
    return null;
  }

  const standing = category.currentUser;
  const showPersonalRow = Boolean(standing && !standing.isInTop5);

  return (
    <div className="rounded-2xl border border-line/80 bg-panel p-4 shadow-[var(--surface-shine)]">
      <div className="flex items-center justify-between gap-2 border-b border-line/60 pb-2.5">
        <h3 className="text-xs font-semibold uppercase tracking-[0.1em] text-muted">
          {strings.leaderboardTitle}
        </h3>
        {cohortName && <span className="text-xs text-muted">{cohortName}</span>}
      </div>
      {category.topEntries.length === 0 ? (
        <p className="mt-3 text-xs text-muted">{strings.leaderboardEmpty}</p>
      ) : (
        <ol className="mt-2.5 space-y-1.5">
          {category.topEntries.map((entry) => (
            <li
              key={`${entry.rank}-${entry.displayName}`}
              className={`flex items-center justify-between gap-2 rounded-xl px-2.5 py-1.5 text-sm ${
                entry.isCurrentUser ? "border border-accent/40 bg-accent/10" : "bg-panel-2/50"
              }`}
            >
              <div className="flex min-w-0 items-center gap-2.5">
                <span
                  className={`tabular inline-flex size-6 shrink-0 items-center justify-center rounded-full text-xs font-semibold ${
                    entry.rank === 1 ? "bg-accent text-ink" : "bg-panel text-muted"
                  }`}
                >
                  {entry.rank}
                </span>
                <span className="truncate font-medium text-ink">
                  {entry.displayName}
                  {entry.isCurrentUser && (
                    <span className="ml-1.5 rounded-full bg-accent/20 px-1.5 py-0.5 text-[10px] font-semibold text-accent">
                      {strings.leaderboardYouBadge}
                    </span>
                  )}
                </span>
              </div>
              <span className="tabular shrink-0 text-xs font-semibold text-accent">
                {formatBestThreshold(segmentKey, entry.thresholdDb, entry.thresholdStatus)}
              </span>
            </li>
          ))}
        </ol>
      )}
      {showPersonalRow && standing && (
        <div className="mt-3 border-t border-line/60 pt-2.5 text-xs text-muted">
          {strings.leaderboardYourBest}:{" "}
          <span className="tabular font-semibold text-ink">
            {formatBestThreshold(segmentKey, standing.thresholdDb, standing.thresholdStatus)}
          </span>{" "}
          {standing.isHiddenByOptOut ? (
            <span>({strings.leaderboardHiddenNote})</span>
          ) : (
            <span className="tabular font-medium text-accent">
              (#{standing.rank} {strings.leaderboardInCohort})
            </span>
          )}
        </div>
      )}
    </div>
  );
}

export function SourcePage() {
  const { moduleSlug = "", sourceSlug = "" } = useParams();
  const isMixedPool = sourceSlug === "mixed";
  const isAdaptiveEq = moduleSlug === "adaptive-eq";
  const showPractice = !isMixedPool && (moduleSlug === "eq" || moduleSlug === "compression");

  const me = useMe();
  const tree = useTree(moduleSlug, sourceSlug);
  const intro = useIntro(moduleSlug, sourceSlug);
  const leaderboard = useAdaptiveEqLeaderboard(isAdaptiveEq);
  const updateVisibility = useUpdateLeaderboardVisibility();
  const cta = intro.data ? introCta(intro.data) : null;

  const isStudent = me.data?.role === "Student";
  const optedIn = leaderboard.data?.currentUserOptedIn ?? me.data?.showOnLeaderboard ?? true;
  const isEqFrequency = moduleSlug === "eq-frequency";
  const isSingleColumnTree = !isAdaptiveEq && tree.data?.segments.length === 1;
  const isCenteredHeader = isSingleColumnTree || isEqFrequency;
  const showSubtitle = !isMixedPool || isAdaptiveEq;

  return (
    <Shell>
      <Link
        to={isMixedPool ? "/" : `/modules/${moduleSlug}`}
        className="text-sm font-medium text-muted transition hover:text-accent"
      >
        ← {isMixedPool ? strings.dashboard : strings.sources}
      </Link>
      <QueryState isPending={tree.isPending} error={tree.error} onRetry={() => void tree.refetch()}>
        {tree.data && (
          <>
            <div
              className={`mt-4 mb-8 flex gap-4 ${
                isCenteredHeader
                  ? "mx-auto max-w-2xl flex-col items-center text-center"
                  : "flex-wrap items-end justify-between"
              }`}
            >
              <div>
                {showSubtitle && (
                  <p className="text-sm font-medium text-accent">
                    {isAdaptiveEq ? tree.data.source.name : tree.data.module.name}
                  </p>
                )}
                <h1 className="text-3xl font-semibold tracking-tight">
                  {isMixedPool ? tree.data.module.name : tree.data.source.name}
                </h1>
                {isEqFrequency && (
                  <p className="mt-2 max-w-2xl text-sm leading-relaxed text-muted">
                    Prepoznaj frekvenciju na kojoj je primijenjena EQ promjena.
                  </p>
                )}
                {isAdaptiveEq && (
                  <p className="mt-2 text-sm leading-relaxed text-muted">
                    Odaberi varijantu vježbe. Svaka sesija počinje na ±12 dB, ima 40 pokušaja i na kraju izračunava najmanju EQ promjenu koju možeš pouzdano detektirati.
                  </p>
                )}
              </div>
              {showPractice && (
                <Link to={`/modules/${moduleSlug}/sources/${sourceSlug}/practice`}>
                  <Button variant="ghost">{strings.practice}</Button>
                </Link>
              )}
              {isAdaptiveEq && isStudent && (
                <label className="inline-flex cursor-pointer items-center gap-2.5 rounded-full border border-line bg-panel px-4 py-2 text-xs font-medium text-ink shadow-[var(--surface-shine)]">
                  <input
                    type="checkbox"
                    className="size-4 accent-[var(--accent)]"
                    checked={optedIn}
                    disabled={updateVisibility.isPending}
                    onChange={(event) => updateVisibility.mutate(event.target.checked)}
                  />
                  <span>{strings.leaderboardOptInLabel}</span>
                </label>
              )}
            </div>
            {cta && (
              <div className="mb-8 rounded-3xl border border-accent/20 bg-accent/10 p-6 shadow-[var(--surface-shine)]">
                <p className="text-sm font-medium text-accent">{strings.introTitle}</p>
                <p className="mt-2 text-lg font-semibold tracking-tight">
                  {cta === "continue-b" ? strings.introContinue : strings.introStart}
                </p>
                <p className="mt-2 w-full text-sm text-muted">
                  {cta === "continue-b" ? strings.introLeadB : strings.introLead}
                </p>
                <Link to={`/modules/${moduleSlug}/sources/${sourceSlug}/intro`} className="mt-5 block">
                  <Button className="w-full py-3.5 text-base">
                    {cta === "continue-b" ? strings.continueIntro : strings.introStart}
                  </Button>
                </Link>
              </div>
            )}
            {isAdaptiveEq ? (
              <div className="grid items-start gap-5 md:grid-cols-3">
                {tree.data.segments.map((segment) => {
                  const level = segment.levels[0];
                  if (!level) return null;
                  const meta = adaptiveVariantMeta[segment.key];
                  const bestResultLabel = formatBestThreshold(
                    segment.key,
                    level.bestThresholdDb,
                    level.bestThresholdStatus
                  );
                  const categoryLeaderboard = leaderboard.data?.categories.find(
                    (c) => c.segmentKey === segment.key
                  );
                  return (
                    <div key={level.levelId} className="flex flex-col gap-4">
                      <Link
                        to={`/modules/${moduleSlug}/sources/${sourceSlug}/levels/${level.levelId}`}
                        className="group flex flex-col justify-between rounded-2xl border-2 border-accent/45 bg-panel p-6 shadow-[var(--surface-shine)] transition duration-150 hover:-translate-y-0.5 hover:border-accent hover:shadow-[0_16px_34px_rgba(62,224,198,0.12)]"
                      >
                        <div>
                          <span className="inline-flex rounded-full bg-accent/15 px-2.5 py-0.5 text-xs font-semibold tabular text-accent">
                            {meta?.badge ?? segment.name}
                          </span>
                          <h2 className="mt-3 text-xl font-semibold tracking-tight text-ink">
                            {level.title}
                          </h2>
                          {meta?.lead && (
                            <p className="mt-2 text-sm leading-relaxed text-muted">
                              {meta.lead}
                            </p>
                          )}
                        </div>
                        <div className="mt-6 flex items-end justify-between border-t border-line/60 pt-4">
                          <div>
                            <p className="text-xs text-muted">{strings.attempts}</p>
                            <p className="tabular mt-0.5 text-lg font-semibold text-ink">
                              {level.attemptCount}
                            </p>
                          </div>
                          <div className="text-right">
                            <p className="text-xs text-muted">Najbolji rezultat</p>
                            <p className="tabular mt-0.5 text-lg font-semibold text-accent">
                              {bestResultLabel}
                            </p>
                          </div>
                        </div>
                      </Link>
                      <AdaptiveLeaderboardBox
                        segmentKey={segment.key}
                        cohortName={leaderboard.data?.cohortName ?? null}
                        category={categoryLeaderboard}
                      />
                    </div>
                  );
                })}
              </div>
            ) : (
              <ProgressionTree tree={tree.data} moduleSlug={moduleSlug} sourceSlug={sourceSlug} />
            )}
          </>
        )}
      </QueryState>
    </Shell>
  );
}
