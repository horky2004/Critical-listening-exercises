import { Link, useParams } from "react-router-dom";
import { useIntro, useTree } from "../../api/hooks";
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

function formatBestThreshold(
  segmentKey: string,
  bestThresholdDb?: number | null,
  bestThresholdStatus?: "converged" | "floor" | "ceiling" | null
): string {
  const sign = adaptiveVariantMeta[segmentKey]?.sign ?? "±";
  if (bestThresholdStatus === "floor" && bestThresholdDb != null) {
    return `≤ ${sign}${bestThresholdDb} dB`;
  }
  if (bestThresholdDb != null) {
    return `${sign}${bestThresholdDb} dB`;
  }
  if (bestThresholdStatus === "ceiling") {
    return `> ${sign}12 dB`;
  }
  return "—";
}

export function SourcePage() {
  const { moduleSlug = "", sourceSlug = "" } = useParams();
  const tree = useTree(moduleSlug, sourceSlug);
  const intro = useIntro(moduleSlug, sourceSlug);
  const cta = intro.data ? introCta(intro.data) : null;

  const isMixedPool = sourceSlug === "mixed";
  const isAdaptiveEq = moduleSlug === "adaptive-eq";
  const showPractice = !isMixedPool && (moduleSlug === "eq" || moduleSlug === "compression");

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
            <div className="mt-4 mb-8 flex flex-wrap items-end justify-between gap-4">
              <div>
                <p className="text-sm font-medium text-accent">
                  {isAdaptiveEq ? tree.data.source.name : tree.data.module.name}
                </p>
                <h1 className="text-3xl font-semibold tracking-tight">
                  {isMixedPool ? tree.data.module.name : tree.data.source.name}
                </h1>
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
              <div className="grid gap-4 md:grid-cols-3">
                {tree.data.segments.map((segment) => {
                  const level = segment.levels[0];
                  if (!level) return null;
                  const meta = adaptiveVariantMeta[segment.key];
                  const bestResultLabel = formatBestThreshold(
                    segment.key,
                    level.bestThresholdDb,
                    level.bestThresholdStatus
                  );
                  return (
                    <Link
                      key={level.levelId}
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
