import { Link } from "react-router-dom";
import { useModules } from "../../api/hooks";
import { Card } from "../../components/Card";
import { ProgressBar } from "../../components/ProgressBar";
import { QueryState } from "../../components/QueryState";
import { Shell } from "../../components/Shell";
import { strings } from "../../lib/strings";

export function DashboardPage() {
  const modules = useModules();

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
        <section>
          <QueryState isPending={modules.isPending} error={modules.error} onRetry={() => void modules.refetch()}>
            <div className="grid gap-5 sm:grid-cols-2">
              {modules.data?.map((module) => {
                const body = (
                  <Card
                    className={`h-full transition duration-150 ${
                      module.isAvailable ? "hover:-translate-y-0.5 hover:border-accent/40 hover:shadow-[var(--lift-card)]" : "opacity-60 border border-dashed border-line/100 border-4"
                    }`}
                  >
                    <div className="flex items-start justify-between gap-4">
                      <div>
                        <h2 className="text-xl font-semibold tracking-tight">{module.name}</h2>
                        <p className="mt-2 text-sm leading-6 text-muted">{module.description}</p>
                      </div>
                      {!module.isAvailable && (
                        <span className="rounded-full border border-line bg-panel-2 px-3 py-1 text-xs font-medium text-muted">
                          {strings.lockedModule}
                        </span>
                      )}
                    </div>
                    <div className="mt-8 space-y-2">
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
                      <p className="mt-3 text-xs text-muted">
                        {module.unavailableReason === "NotEnabledForCohort"
                          ? strings.unavailableCohort
                          : strings.unavailableGlobally}
                      </p>
                    )}
                  </Card>
                );

                return module.isAvailable ? (
                  <Link key={module.slug} to={`/modules/${module.slug}`}>
                    {body}
                  </Link>
                ) : (
                  <div key={module.slug} aria-disabled="true">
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
