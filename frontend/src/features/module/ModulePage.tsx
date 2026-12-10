import { Link, Navigate, useParams } from "react-router-dom";
import { useSources } from "../../api/hooks";
import { Card } from "../../components/Card";
import { ProgressBar } from "../../components/ProgressBar";
import { QueryState } from "../../components/QueryState";
import { Shell } from "../../components/Shell";
import { strings } from "../../lib/strings";

export function ModulePage() {
  const { moduleSlug = "" } = useParams();
  const sources = useSources(moduleSlug);

  // Prosireni moduli koriste jedan zajednicki nasumicni bazen izvora ("mixed"),
  // pa preskacemo ekran odabira izvora i vodimo studenta izravno na stablo razina.
  if (sources.data?.sources.length === 1 && sources.data.sources[0].slug === "mixed") {
    return <Navigate to={`/modules/${moduleSlug}/sources/mixed`} replace />;
  }
  const intro =
    moduleSlug === "eq"
      ? strings.eqModuleIntro
      : moduleSlug === "compression"
        ? strings.compressionModuleIntro
        : null;

  const sourceCards = (
    <div className="grid gap-5 sm:grid-cols-2">
      {sources.data?.sources.map((source) => {
        const body = (
          <Card
            className={`h-full transition duration-150 ${
              source.isAvailable ? "hover:-translate-y-0.5 hover:border-accent/40 hover:shadow-[var(--lift-card)]" : "opacity-60"
            }`}
          >
            <div className="flex items-start justify-between gap-3">
              <h2 className="text-lg font-semibold tracking-tight">{source.name}</h2>
              {!source.isAvailable && (
                <span className="rounded-full border border-line bg-panel-2 px-3 py-1 text-xs font-medium text-muted">
                  {strings.sourceLocked}
                </span>
              )}
            </div>
            <div className="mt-6 space-y-2">
              <ProgressBar value={source.completedLevelCount} max={source.levelCount} />
              <p className="tabular text-sm text-muted">
                {source.completedLevelCount}/{source.levelCount} savladano
              </p>
            </div>
            {!source.isAvailable && (
              <p className="mt-3 text-xs text-muted">{strings.sourceLockedHint}</p>
            )}
          </Card>
        );

        return source.isAvailable ? (
          <Link key={source.slug} to={`/modules/${moduleSlug}/sources/${source.slug}`}>
            {body}
          </Link>
        ) : (
          <div key={source.slug} aria-disabled="true">
            {body}
          </div>
        );
      })}
    </div>
  );

  return (
    <Shell>
      <div className="mx-auto max-w-[1440px]">
        <Link to="/" className="inline-block text-sm font-medium text-muted transition hover:text-accent">
          ← {strings.dashboard}
        </Link>
        <QueryState isPending={sources.isPending} error={sources.error} onRetry={() => void sources.refetch()}>
          {intro ? (
            <div className="mt-4 grid items-start gap-8 lg:grid-cols-[340px_minmax(0,1fr)] xl:grid-cols-[400px_minmax(0,1fr)] xl:gap-10">
              <aside className="lg:border-r lg:border-line/70 lg:pr-8 xl:pr-10">
                <h1 className="text-3xl font-semibold tracking-tight">{sources.data?.module.name}</h1>
                <div className="mt-4 space-y-3">
                  {intro.map((paragraph) => (
                    <p key={paragraph} className="text-sm leading-7 text-muted">
                      {paragraph}
                    </p>
                  ))}
                </div>
              </aside>
              <section>
                <p className="mb-4 text-sm font-medium text-muted">{strings.sources}</p>
                {sourceCards}
              </section>
            </div>
          ) : (
            <div className="mx-auto mt-4 max-w-3xl">
              <h1 className="text-3xl font-semibold tracking-tight">{sources.data?.module.name}</h1>
              <p className="mb-8 mt-4 text-center text-sm text-muted">{strings.sources}</p>
              {sourceCards}
            </div>
          )}
        </QueryState>
      </div>
    </Shell>
  );
}
