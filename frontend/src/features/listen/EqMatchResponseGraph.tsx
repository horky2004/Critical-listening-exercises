import { combinedMagnitudeDb, logFrequencyPoints, type EqFilterSpec } from "../../audio/peakingResponse";
import { formatHz } from "../../lib/format";

const MIN_HZ = 20;
const MAX_HZ = 20000;
const MIN_DB = -18;
const MAX_DB = 18;
const WIDTH = 800;
const HEIGHT = 260;
const LEFT = 46;
const RIGHT = 18;
const TOP = 18;
const BOTTOM = 32;
const FREQ_TICKS = [20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000];
const DB_TICKS = [12, 6, 0, -6, -12];

type Props = {
  studentFilters: readonly EqFilterSpec[];
  targetFilters?: readonly EqFilterSpec[];
  maxDeviationHz?: number;
};

export function EqMatchResponseGraph({ studentFilters, targetFilters, maxDeviationHz }: Props) {
  const plotW = WIDTH - LEFT - RIGHT;
  const plotH = HEIGHT - TOP - BOTTOM;
  const freqs = logFrequencyPoints(MIN_HZ, MAX_HZ, 240);
  const zeroY = yOf(0, plotH);

  const studentPts = freqs.map((hz) => {
    const db = clampDb(combinedMagnitudeDb(hz, studentFilters));
    return `${xOf(hz, plotW).toFixed(2)},${yOf(db, plotH).toFixed(2)}`;
  });
  const studentLine = `M ${studentPts.join(" L ")}`;
  const studentFill = `M ${xOf(MIN_HZ, plotW)} ${zeroY} L ${studentPts.join(" L ")} L ${xOf(MAX_HZ, plotW)} ${zeroY} Z`;

  let targetLine: string | null = null;
  if (targetFilters && targetFilters.length > 0) {
    const targetPts = freqs.map((hz) => {
      const db = clampDb(combinedMagnitudeDb(hz, targetFilters));
      return `${xOf(hz, plotW).toFixed(2)},${yOf(db, plotH).toFixed(2)}`;
    });
    targetLine = `M ${targetPts.join(" L ")}`;
  }

  return (
    <figure className="overflow-hidden rounded-2xl border border-[#2a2a2a] bg-[#1b1b1b] shadow-[0_12px_28px_rgba(21,32,51,0.18)]">
      <figcaption className="flex flex-wrap items-center justify-between gap-2 px-4 pt-3 text-xs sm:text-sm">
        <span className="font-semibold text-[#e6d25a]">Frekvencijski odziv (Moj EQ)</span>
        <div className="flex items-center gap-4 text-xs text-[#d8d8d8]">
          <span className="inline-flex items-center gap-1.5">
            <span className="inline-block h-2 w-4 rounded-full bg-[#e6d25a]" />
            Moj EQ
          </span>
          {targetLine && (
            <span className="inline-flex items-center gap-1.5">
              <span className="inline-block h-2 w-4 rounded-full bg-[#4ade80]" />
              Ciljni EQ
            </span>
          )}
          {maxDeviationHz != null && (
            <span className="text-[#f87171]">
              Maks. odstupanje: {formatHz(maxDeviationHz)}
            </span>
          )}
        </div>
      </figcaption>
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        role="img"
        aria-label="Frekvencijski odziv EQ filtara"
        className="block h-auto w-full"
      >
        <rect x={LEFT} y={TOP} width={plotW} height={plotH} fill="#141414" />
        {FREQ_TICKS.map((hz) => (
          <line
            key={`f-${hz}`}
            x1={xOf(hz, plotW)}
            x2={xOf(hz, plotW)}
            y1={TOP}
            y2={TOP + plotH}
            stroke={hz === 1000 ? "#4a4a4a" : "#2e2e2e"}
            strokeWidth="1"
          />
        ))}
        {DB_TICKS.map((db) => (
          <line
            key={`db-${db}`}
            x1={LEFT}
            x2={LEFT + plotW}
            y1={yOf(db, plotH)}
            y2={yOf(db, plotH)}
            stroke={db === 0 ? "#5c5c5c" : "#2e2e2e"}
            strokeWidth={db === 0 ? 1.4 : 1}
          />
        ))}
        <path d={studentFill} fill="#e6d25a" fillOpacity="0.14" />
        {targetLine && (
          <path
            d={targetLine}
            fill="none"
            stroke="#4ade80"
            strokeWidth="2.4"
            strokeDasharray="6 4"
            strokeLinejoin="round"
          />
        )}
        <path d={studentLine} fill="none" stroke="#e6d25a" strokeWidth="2.4" strokeLinejoin="round" />

        {maxDeviationHz != null && (
          <line
            x1={xOf(maxDeviationHz, plotW)}
            x2={xOf(maxDeviationHz, plotW)}
            y1={TOP}
            y2={TOP + plotH}
            stroke="#f87171"
            strokeWidth="1.4"
            strokeDasharray="3 3"
          />
        )}

        {studentFilters.map((f, idx) => {
          const yVal = f.type === "highpass" || f.type === "lowpass" ? -3 : clampDb(f.gainDb);
          return (
            <g key={idx}>
              <circle
                cx={xOf(f.frequencyHz, plotW)}
                cy={yOf(yVal, plotH)}
                r="6"
                fill="#1b1b1b"
                stroke="#f3e27a"
                strokeWidth="2"
              />
              <circle cx={xOf(f.frequencyHz, plotW)} cy={yOf(yVal, plotH)} r="2.2" fill="#f3e27a" />
            </g>
          );
        })}

        {FREQ_TICKS.filter((hz) => hz !== 20 && hz !== 20000).map((hz) => (
          <text
            key={`fl-${hz}`}
            x={xOf(hz, plotW)}
            y={HEIGHT - 10}
            textAnchor="middle"
            fill="#9a9a9a"
            fontSize="11"
          >
            {hz >= 1000 ? `${hz / 1000}k` : String(hz)}
          </text>
        ))}
        {DB_TICKS.map((db) => (
          <text
            key={`dl-${db}`}
            x={LEFT - 8}
            y={yOf(db, plotH) + 4}
            textAnchor="end"
            fill="#9a9a9a"
            fontSize="11"
          >
            {db > 0 ? `+${db}` : db}
          </text>
        ))}
      </svg>
    </figure>
  );
}

function xOf(hz: number, plotW: number): number {
  const clamped = Math.min(MAX_HZ, Math.max(MIN_HZ, hz));
  const t = (Math.log10(clamped) - Math.log10(MIN_HZ)) / (Math.log10(MAX_HZ) - Math.log10(MIN_HZ));
  return LEFT + t * plotW;
}

function yOf(db: number, plotH: number): number {
  const t = (MAX_DB - db) / (MAX_DB - MIN_DB);
  return TOP + t * plotH;
}

function clampDb(db: number): number {
  return Math.min(MAX_DB, Math.max(MIN_DB, db));
}
