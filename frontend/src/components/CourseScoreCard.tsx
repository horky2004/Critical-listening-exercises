import { useState } from "react";
import type { CourseScoreCriterion, CourseScoreSummary } from "../api/types";
import { strings } from "../lib/strings";
import { Card } from "./Card";
import { ProgressBar } from "./ProgressBar";

export function formatPoints(value: number): string {
  return value.toLocaleString("hr-HR", { maximumFractionDigits: 2 });
}

export function CourseScoreCard({
  score,
  defaultExpanded = false,
  className = ""
}: {
  score: CourseScoreSummary;
  defaultExpanded?: boolean;
  className?: string;
}) {
  const [expanded, setExpanded] = useState(defaultExpanded);

  const groups: { name: string; items: CourseScoreCriterion[] }[] = [];
  for (const item of score.criteria) {
    const existing = groups.find((g) => g.name === item.group);
    if (existing) {
      existing.items.push(item);
    } else {
      groups.push({ name: item.group, items: [item] });
    }
  }

  return (
    <Card className={className}>
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <p className="text-xs font-semibold uppercase tracking-[0.12em] text-muted">
            {strings.courseScoreTitle}
          </p>
          <p className="tabular mt-1 text-2xl font-semibold tracking-tight">
            {formatPoints(score.earnedPoints)}{" "}
            <span className="text-base font-normal text-muted">
              / {formatPoints(score.maxPoints)} {strings.courseScorePointsUnit}
            </span>
          </p>
        </div>
        <button
          type="button"
          aria-expanded={expanded}
          onClick={() => setExpanded((prev) => !prev)}
          className="inline-flex cursor-pointer items-center gap-1.5 rounded-full border border-line bg-panel-2 px-3.5 py-1.5 text-xs font-medium text-ink transition hover:border-accent/50"
        >
          <span>{strings.courseScoreCriteriaToggle}</span>
          <span
            aria-hidden="true"
            className={`text-[10px] text-muted transition-transform duration-150 ${expanded ? "rotate-180" : ""}`}
          >
            ▾
          </span>
        </button>
      </div>
      <div className="mt-4">
        <ProgressBar value={score.earnedPoints} max={score.maxPoints} />
      </div>
      {expanded && (
        <div className="mt-5 grid gap-4 border-t border-line/70 pt-5 md:grid-cols-2">
          {groups.map((group) => {
            const groupEarned = group.items.reduce((sum, i) => sum + i.earnedPoints, 0);
            const groupMax = group.items.reduce((sum, i) => sum + i.maxPoints, 0);
            return (
              <div key={group.name} className="rounded-2xl border border-line/70 bg-panel-2/50 p-4">
                <div className="flex items-center justify-between gap-2">
                  <h3 className="text-xs font-semibold uppercase tracking-[0.08em] text-muted">{group.name}</h3>
                  <span className="tabular text-xs font-semibold text-ink">
                    {formatPoints(groupEarned)} / {formatPoints(groupMax)}
                  </span>
                </div>
                <ul className="mt-3 space-y-2.5">
                  {group.items.map((item) => {
                    const partial = !item.isCompleted && item.earnedPoints > 0;
                    return (
                      <li key={item.key} className="flex items-start justify-between gap-3 text-xs leading-5">
                        <div className="flex items-start gap-2">
                          <span
                            aria-hidden="true"
                            className={`mt-0.5 shrink-0 font-semibold ${
                              item.isCompleted ? "text-good" : partial ? "text-accent" : "text-muted"
                            }`}
                          >
                            {item.isCompleted ? "✓" : partial ? "◐" : "○"}
                          </span>
                          <div>
                            <p className={item.isCompleted ? "font-medium text-ink" : "font-medium text-ink/85"}>
                              {item.title}
                            </p>
                            <p className="text-[11px] text-muted">{item.description}</p>
                            {item.progressHint && !item.isCompleted && (
                              <p className="tabular mt-0.5 text-[11px] font-medium text-accent">{item.progressHint}</p>
                            )}
                          </div>
                        </div>
                        <span
                          className={`tabular shrink-0 rounded-full px-2 py-0.5 text-[11px] font-semibold ${
                            item.isCompleted
                              ? "bg-good/10 text-good"
                              : partial
                                ? "bg-accent/10 text-accent"
                                : "bg-panel text-muted"
                          }`}
                        >
                          {formatPoints(item.earnedPoints)}/{formatPoints(item.maxPoints)}
                        </span>
                      </li>
                    );
                  })}
                </ul>
              </div>
            );
          })}
        </div>
      )}
    </Card>
  );
}
