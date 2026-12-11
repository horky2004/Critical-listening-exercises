import { useState } from "react";
import { Link } from "react-router-dom";
import { useModules, useMyScore } from "../../api/hooks";
import { Card } from "../../components/Card";
import { CourseScoreCard } from "../../components/CourseScoreCard";
import { ProgressBar } from "../../components/ProgressBar";
import { QueryState } from "../../components/QueryState";
import { Shell } from "../../components/Shell";
import { strings } from "../../lib/strings";

export function DashboardPage() {
  const modules = useModules();
  const score = useMyScore();
  const [expandedPrereqs, setExpandedPrereqs] = useState<Record<string, boolean>>({});

  return (
    <Shell>
      <div className="mx-auto mt-4 grid max-w-[1440px] items-start gap-8 lg:grid-cols-[340px_minmax(0,1fr)] xl:grid-cols-[400px_minmax(0,1fr)] xl:gap-10">
        <aside className="lg:border-r lg:border-line/70 lg:pr-8 xl:pr-10">
          <h2 className="text-3xl font-semibold tracking-tight">{strings.homeIntroTitle}</h2>
          <p className="mt-4 text-sm leading-7 text-muted">{strings.homeIntroLead}</p>
          <p className="mt-3 text-sm leading-7 text-muted">{strings.homeIntroPractice}</p>
          <h2 className="mt-8 text-2xl font-semibold tracking-tight">{strings.homeIntroHowTitle}</h2>
          <p className="mt-3 text-sm leading-7 text-muted">{strings.homeIntroHowLead}</p>
          <p className="mt-3 text-sm leading-7 text-muted">{strings.homeIntroHowBody}</p>
        </aside>
        <section className="space-y-5">
          {score.data && <CourseScoreCard score={score.data} defaultExpanded={false} />}
          <QueryState isPending={modules.isPending} error={modules.error} onRetry={() => void modules.refetch()}>
            <div className="grid gap-5 sm:grid-cols-2">
              {modules.data?.map((module) => {
                const prereqs = module.prerequisites ?? [];
                const metCount = prereqs.filter((p) => p.isMet).length;
                const isPrereqLocked = !module.isAvailable && module.unavailableReason === "PrerequisitesNotMet";
                const isExpanded = Boolean(expandedPrereqs[module.slug]);

                const body = (
                  <Card
                    className={`flex h-full flex-col justify-between transition duration-150 ${
                      module.isAvailable
                        ? "hover:-translate-y-0.5 hover:border-accent/40 hover:shadow-[var(--lift-card)]"
                        : "opacity-60 border border-dashed border-line/100 border-4"
                    }`}
                  >
                    <div>
                      <div className="flex items-start justify-between gap-4">
                        <div>
                          <h2 className="text-xl font-semibold tracking-tight">{module.name}</h2>
                          <p className="mt-2 text-sm leading-6 text-muted">{module.description}</p>
                        </div>
                        {!module.isAvailable && (
                          <span className="shrink-0 rounded-full border border-line bg-panel-2 px-3 py-1 text-xs font-medium text-muted">
                            {strings.lockedModule}
                          </span>
                        )}
                      </div>
                    </div>
                    <div className="mt-8">
                      <div className="space-y-2">
                        <ProgressBar value={module.completedLevelCount} max={module.totalLevelCount} />
                        <p className="tabular text-sm text-muted">
                          {module.completedLevelCount}/{module.totalLevelCount} savladano ·{" "}
                          {module.slug === "adaptive-eq"
                            ? "ružičasti šum"
                            : module.sourceCount === 1
                              ? "nasumični izvori"
                              : `${module.sourceCount} audio izvora`}
                        </p>
                      </div>
                      {!module.isAvailable && (
                        isPrereqLocked && prereqs.length > 0 ? (
                          <div className="mt-3">
                            <button
                              type="button"
                              aria-expanded={isExpanded}
                              onClick={() =>
                                setExpandedPrereqs((prev) => ({ ...prev, [module.slug]: !prev[module.slug] }))
                              }
                              className="inline-flex cursor-pointer items-center gap-1.5 rounded-full border border-line bg-panel-2 px-3 py-1 text-xs font-medium text-ink transition hover:border-accent/50"
                            >
                              <span>{strings.unlockRequirementsButton}</span>
                              <span className="tabular text-muted">
                                ({metCount}/{prereqs.length})
                              </span>
                              <span
                                aria-hidden="true"
                                className={`text-[10px] text-muted transition-transform duration-150 ${
                                  isExpanded ? "rotate-180" : ""
                                }`}
                              >
                                ▾
                              </span>
                            </button>
                            {isExpanded && (
                              <div className="mt-2.5 rounded-xl border border-line/80 bg-panel-2/70 p-3">
                                <p className="text-xs font-medium text-muted">{strings.unlockRequirementsTitle}</p>
                                <ul className="mt-1.5 space-y-1">
                                  {prereqs.map((req) => (
                                    <li
                                      key={req.label}
                                      className={`flex items-start gap-2 text-xs leading-5 ${
                                        req.isMet ? "text-good" : "text-muted"
                                      }`}
                                    >
                                      <span aria-hidden="true" className="mt-0.5 shrink-0 font-semibold">
                                        {req.isMet ? "✓" : "○"}
                                      </span>
                                      <span className={req.isMet ? "line-through opacity-80" : ""}>{req.label}</span>
                                    </li>
                                  ))}
                                </ul>
                              </div>
                            )}
                          </div>
                        ) : (
                          <p className="mt-3 text-xs text-muted">
                            {module.slug === "compression-match"
                              ? strings.unavailableCompressionMatchTeacher
                              : module.unavailableReason === "NotEnabledForCohort"
                                ? strings.unavailableCohort
                                : strings.unavailableGlobally}
                          </p>
                        )
                      )}
                    </div>
                  </Card>
                );

                return module.isAvailable ? (
                  <Link key={module.slug} to={`/modules/${module.slug}`}>
                    {body}
                  </Link>
                ) : (
                  <div key={module.slug}>
                    {body}
                  </div>
                );
              })}
            </div>
          </QueryState>
        </section>
      </div>
    </Shell>
  );
}
