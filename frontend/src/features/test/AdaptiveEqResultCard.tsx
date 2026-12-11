import type { AdaptiveEqSummary } from "../../api/types";

function formatMagnitude(direction: AdaptiveEqSummary["direction"], value: number): string {
  const rounded = Number.isInteger(value) ? String(value) : value.toFixed(1);
  if (direction === "boost") {
    return `+${rounded} dB`;
  }
  if (direction === "cut") {
    return `-${rounded} dB`;
  }
  return `±${rounded} dB`;
}

export function AdaptiveEqResultCard({
  summary,
  correctAnswers,
  questionCount
}: {
  summary: AdaptiveEqSummary;
  correctAnswers: number;
  questionCount: number;
}) {
  const prefix = summary.direction === "boost" ? "+" : summary.direction === "cut" ? "-" : "±";

  let headline: string;
  let note: string;
  if (summary.thresholdStatus === "ceiling" || summary.reliableThresholdDb === null) {
    headline = `> ${prefix}12 dB`;
    note = `Na razini ${prefix}12 dB još nije postignuta pouzdana detekcija. Pokušaj ponovo uz fokus na karakteristične frekvencije.`;
  } else if (summary.thresholdStatus === "floor") {
    headline = `≤ ${formatMagnitude(summary.direction, summary.reliableThresholdDb)}`;
    note = "Dosegnuta je najmanja promjena u vježbi — pouzdano prepoznaješ i najsuptilnije EQ promjene.";
  } else {
    headline = formatMagnitude(summary.direction, summary.reliableThresholdDb);
    note =
      "Prosječna EQ promjena u zadnjih 15 pokušaja (mjerna zona 26–40), nakon početne faze spuštanja i kalibracije.";
  }

  return (
    <div className="space-y-5">
      <div className="rounded-3xl border border-accent/30 bg-panel p-8 shadow-[var(--surface-shine)]">
        <p className="text-xs font-semibold uppercase tracking-[0.16em] text-accent">
          Pouzdano detektirana EQ promjena
        </p>
        <p className="tabular mt-2 text-5xl font-semibold tracking-tight text-ink">{headline}</p>
        <p className="mt-3 max-w-2xl text-sm leading-6 text-muted">{note}</p>

        <div className="mt-6 grid gap-3 sm:grid-cols-3">
          <div className="rounded-2xl border border-line bg-panel-2/70 p-4">
            <p className="text-xs text-muted">Točni odgovori</p>
            <p className="tabular mt-1 text-2xl font-semibold">
              {correctAnswers} / {questionCount}
            </p>
          </div>
          <div className="rounded-2xl border border-line bg-panel-2/70 p-4">
            <p className="text-xs text-muted">Najmanja pogođena promjena</p>
            <p className="tabular mt-1 text-2xl font-semibold">
              {summary.lowestCorrectDb != null
                ? formatMagnitude(summary.direction, summary.lowestCorrectDb)
                : "—"}
            </p>
          </div>
          <div className="rounded-2xl border border-line bg-panel-2/70 p-4">
            <p className="text-xs text-muted">Završna razina</p>
            <p className="tabular mt-1 text-2xl font-semibold">
              {formatMagnitude(summary.direction, summary.finalGainDb)}
            </p>
          </div>
        </div>
      </div>

      {summary.trials.length > 0 && <StaircaseChart summary={summary} />}
    </div>
  );
}

function StaircaseChart({ summary }: { summary: AdaptiveEqSummary }) {
  const width = 800;
  const height = 240;
  const left = 52;
  const right = 20;
  const top = 20;
  const bottom = 34;
  const plotW = width - left - right;
  const plotH = height - top - bottom;
  const maxDb = 12;
  const yTicks = [12, 9, 6, 3, 0];
  const n = summary.trials.length;
  const scoringWindowSize = Math.min(15, n);
  const scoringStartIndex = n - scoringWindowSize + 1;

  const xOf = (index: number) =>
    n <= 1 ? left + plotW / 2 : left + ((index - 1) / (n - 1)) * plotW;
  const yOf = (db: number) => top + ((maxDb - Math.min(maxDb, Math.max(0, db))) / maxDb) * plotH;

  const linePath = summary.trials
    .map((trial, i) => `${i === 0 ? "M" : "L"} ${xOf(trial.questionIndex).toFixed(1)},${yOf(Math.abs(trial.gainDb)).toFixed(1)}`)
    .join(" ");

  const xTicks = [1, 10, 20, scoringStartIndex, 30, n]
    .filter((v, idx, arr) => v >= 1 && v <= n && arr.indexOf(v) === idx)
    .sort((a, b) => a - b);

  const zoneStartX = xOf(scoringStartIndex);
  const zoneEndX = xOf(n);

  return (
    <figure className="overflow-hidden rounded-2xl border border-line bg-panel p-4 shadow-[var(--card-shadow)]">
      <figcaption className="mb-3 flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
        <span className="font-semibold text-ink">Tijek težine kroz {n} pokušaja</span>
        <div className="flex flex-wrap items-center gap-4">
          <span className="inline-flex items-center gap-1.5">
            <span className="inline-block size-2.5 rounded-full bg-good" />
            Točno
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="inline-block size-2.5 rounded-full bg-bad" />
            Netočno
          </span>
          {n >= 15 && (
            <span className="inline-flex items-center gap-1.5">
              <span className="inline-block h-2.5 w-4 rounded-sm border border-accent/35 bg-accent/15" />
              Mjerna zona ({scoringStartIndex}–{n})
            </span>
          )}
          {summary.reliableThresholdDb != null && (
            <span className="inline-flex items-center gap-1.5">
              <span className="inline-block h-0.5 w-4 border-t-2 border-dashed border-accent" />
              Prag ({formatMagnitude(summary.direction, summary.reliableThresholdDb)})
            </span>
          )}
        </div>
      </figcaption>
      <svg
        viewBox={`0 0 ${width} ${height}`}
        role="img"
        aria-label="Graf kretanja EQ pojačanja u dB kroz 40 pokušaja"
        className="block h-auto w-full"
      >
        {n >= 15 && (
          <g>
            <rect
              x={zoneStartX}
              y={top}
              width={Math.max(0, zoneEndX - zoneStartX)}
              height={plotH}
              fill="var(--color-accent)"
              fillOpacity="0.08"
            />
            <line
              x1={zoneStartX}
              x2={zoneStartX}
              y1={top}
              y2={top + plotH}
              stroke="var(--color-accent)"
              strokeOpacity="0.35"
              strokeWidth="1"
              strokeDasharray="4 4"
            />
          </g>
        )}

        {yTicks.map((db) => (
          <g key={db}>
            <line
              x1={left}
              x2={left + plotW}
              y1={yOf(db)}
              y2={yOf(db)}
              stroke="var(--color-line)"
              strokeWidth="1"
            />
            <text
              x={left - 10}
              y={yOf(db) + 4}
              textAnchor="end"
              fill="var(--color-muted)"
              fontSize="11"
            >
              {db} dB
            </text>
          </g>
        ))}

        {xTicks.map((t) => (
          <text
            key={t}
            x={xOf(t)}
            y={height - 10}
            textAnchor="middle"
            fill="var(--color-muted)"
            fontSize="11"
          >
            {t}
          </text>
        ))}

        {summary.reliableThresholdDb != null && (
          <line
            x1={left}
            x2={left + plotW}
            y1={yOf(summary.reliableThresholdDb)}
            y2={yOf(summary.reliableThresholdDb)}
            stroke="var(--color-accent)"
            strokeWidth="2"
            strokeDasharray="6 4"
          />
        )}

        <path
          d={linePath}
          fill="none"
          stroke="var(--color-muted)"
          strokeOpacity="0.65"
          strokeWidth="2"
          strokeLinejoin="round"
        />

        {summary.trials.map((trial) => {
          const cx = xOf(trial.questionIndex);
          const cy = yOf(Math.abs(trial.gainDb));
          return (
            <circle
              key={trial.questionIndex}
              cx={cx}
              cy={cy}
              r="4"
              fill={trial.isCorrect ? "var(--color-good)" : "var(--color-bad)"}
            />
          );
        })}
      </svg>
    </figure>
  );
}
