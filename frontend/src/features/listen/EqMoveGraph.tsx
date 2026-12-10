import type { MouseEvent } from "react";
import { logFrequencyPoints, peakingMagnitudeDb } from "../../audio/peakingResponse";
import { formatGain, formatHz } from "../../lib/format";
import { strings } from "../../lib/strings";

const MIN_HZ = 20;
const MAX_HZ = 20000;
const MIN_DB = -15;
const MAX_DB = 15;
const WIDTH = 800;
const HEIGHT = 280;
const LEFT = 46;
const RIGHT = 18;
const TOP = 18;
const BOTTOM = 32;
const FREQ_TICKS = [20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000];
const DB_TICKS = [12, 6, 0, -6, -12];
const PLOT_W = WIDTH - LEFT - RIGHT;
const PLOT_H = HEIGHT - TOP - BOTTOM;

export type EqMoveBand = { frequencyHz: number; gainDb: number; q: number };

type EqMoveGraphProps = {
  band?: EqMoveBand | null;
  hoverHz?: number | null;
  studentHz?: number | null;
  toleranceOctaves?: number;
  interactive?: boolean;
  locked?: boolean;
  isCorrect?: boolean;
  onHoverHz?: (hz: number | null) => void;
  onPickHz?: (hz: number) => void;
};

export function EqMoveGraph({
  band,
  hoverHz = null,
  studentHz = null,
  toleranceOctaves,
  interactive = false,
  locked = false,
  isCorrect,
  onHoverHz,
  onPickHz
}: EqMoveGraphProps) {
  const label = band ? `${formatHz(Math.round(band.frequencyHz))} · ${formatGain(band.gainDb)}` : null;
  const canPick = interactive && !locked;
  const hoverBandHz = !locked ? hoverHz : null;
  const targetHz = locked && band ? band.frequencyHz : null;

  function hzFromPlotEvent(event: MouseEvent<SVGRectElement>): number {
    const rect = event.currentTarget.getBoundingClientRect();
    if (rect.width <= 0) {
      return MIN_HZ;
    }
    return hzFromNorm((event.clientX - rect.left) / rect.width);
  }

  return (
    <figure className="overflow-hidden rounded-2xl border border-[#2a2a2a] bg-[#1b1b1b] shadow-[0_12px_28px_rgba(21,32,51,0.18)]">
      <figcaption className="flex items-center justify-between px-4 pt-3 text-sm">
        <span className="font-semibold text-[#e6d25a]">
          {canPick ? "Odaberi frekvenciju" : strings.eqMove}
        </span>
        <span className={`tabular font-medium ${hoverBandHz != null ? "text-[#3ee0c6]" : "text-[#d8d8d8]"}`}>
          {locked && label
            ? label
            : hoverBandHz != null
              ? formatHz(Math.round(hoverBandHz))
              : canPick
                ? "Klikni na graf"
                : null}
        </span>
      </figcaption>
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        role={canPick ? "presentation" : "img"}
        aria-label={label ? `${strings.eqMove}: ${label}` : "Frekvencijski graf"}
        className="block h-auto w-full select-none"
      >
        <rect x={LEFT} y={TOP} width={PLOT_W} height={PLOT_H} fill="#141414" />
        {FREQ_TICKS.map((hz) => (
          <line
            key={`f-${hz}`}
            x1={xOf(hz)}
            x2={xOf(hz)}
            y1={TOP}
            y2={TOP + PLOT_H}
            stroke={hz === 1000 ? "#4a4a4a" : "#2e2e2e"}
            strokeWidth="1"
          />
        ))}
        {DB_TICKS.map((db) => (
          <line
            key={`db-${db}`}
            x1={LEFT}
            x2={LEFT + PLOT_W}
            y1={yOf(db)}
            y2={yOf(db)}
            stroke={db === 0 ? "#5c5c5c" : "#2e2e2e"}
            strokeWidth={db === 0 ? 1.4 : 1}
          />
        ))}

        {hoverBandHz != null && toleranceOctaves != null && (
          <ToleranceBand centerHz={hoverBandHz} toleranceOctaves={toleranceOctaves} fill="#3ee0c6" />
        )}
        {locked && studentHz != null && toleranceOctaves != null && (
          <ToleranceBand
            centerHz={studentHz}
            toleranceOctaves={toleranceOctaves}
            fill={isCorrect === false ? "#f06a6a" : "#3dd68c"}
          />
        )}

        {band && <BandCurve band={band} />}

        {targetHz != null && (
          <line
            x1={xOf(targetHz)}
            x2={xOf(targetHz)}
            y1={TOP}
            y2={TOP + PLOT_H}
            stroke="#3dd68c"
            strokeWidth="2"
            pointerEvents="none"
          />
        )}

        {FREQ_TICKS.filter((hz) => hz !== 20 && hz !== 20000).map((hz) => (
          <text
            key={`fl-${hz}`}
            x={xOf(hz)}
            y={HEIGHT - 10}
            textAnchor="middle"
            fill="#9a9a9a"
            fontSize="11"
          >
            {tickHz(hz)}
          </text>
        ))}
        {DB_TICKS.map((db) => (
          <text
            key={`dl-${db}`}
            x={LEFT - 8}
            y={yOf(db) + 4}
            textAnchor="end"
            fill="#9a9a9a"
            fontSize="11"
          >
            {db > 0 ? `+${db}` : db}
          </text>
        ))}

        {interactive && (
          <rect
            x={LEFT}
            y={TOP}
            width={PLOT_W}
            height={PLOT_H}
            fill="transparent"
            className={canPick ? "cursor-crosshair" : "cursor-default"}
            onMouseMove={(event) => {
              if (!canPick) {
                return;
              }
              onHoverHz?.(hzFromPlotEvent(event));
            }}
            onMouseLeave={() => onHoverHz?.(null)}
            onClick={(event) => {
              if (!canPick) {
                return;
              }
              onPickHz?.(hzFromPlotEvent(event));
            }}
          />
        )}

        {hoverBandHz != null && (
          <>
            <line
              x1={xOf(hoverBandHz)}
              x2={xOf(hoverBandHz)}
              y1={TOP}
              y2={TOP + PLOT_H}
              stroke="#3ee0c6"
              strokeWidth="1.5"
              pointerEvents="none"
            />
            <HzBadge x={xOf(hoverBandHz)} y={TOP + 8} hz={hoverBandHz} fill="#3ee0c6" text="#06231d" />
          </>
        )}

        {locked && studentHz != null && (
          <>
            <line
              x1={xOf(studentHz)}
              x2={xOf(studentHz)}
              y1={TOP}
              y2={TOP + PLOT_H}
              stroke="#f5b942"
              strokeWidth="3"
              pointerEvents="none"
            />
            <HzBadge x={xOf(studentHz)} y={TOP + 8} hz={studentHz} fill="#f5b942" text="#080a0e" />
          </>
        )}
      </svg>
    </figure>
  );
}

function BandCurve({ band }: { band: EqMoveBand }) {
  const points = logFrequencyPoints(MIN_HZ, MAX_HZ, 240).map((hz) => {
    const db = clampDb(peakingMagnitudeDb(hz, band));
    return `${xOf(hz).toFixed(2)},${yOf(db).toFixed(2)}`;
  });
  const line = `M ${points.join(" L ")}`;
  const zeroY = yOf(0);
  const fill = `M ${xOf(MIN_HZ)} ${zeroY} L ${points.join(" L ")} L ${xOf(MAX_HZ)} ${zeroY} Z`;
  const nodeX = xOf(band.frequencyHz);
  const nodeY = yOf(clampDb(band.gainDb));

  return (
    <>
      <path d={fill} fill="#e6d25a" fillOpacity="0.16" />
      <path d={line} fill="none" stroke="#e6d25a" strokeWidth="2.4" strokeLinejoin="round" />
      <circle cx={nodeX} cy={nodeY} r="7" fill="#1b1b1b" stroke="#f3e27a" strokeWidth="2.2" />
      <circle cx={nodeX} cy={nodeY} r="2.6" fill="#f3e27a" />
    </>
  );
}

function ToleranceBand({
  centerHz,
  toleranceOctaves,
  fill
}: {
  centerHz: number;
  toleranceOctaves: number;
  fill: string;
}) {
  const lo = xOf(centerHz / 2 ** toleranceOctaves);
  const hi = xOf(centerHz * 2 ** toleranceOctaves);
  const left = Math.max(LEFT, lo);
  const right = Math.min(LEFT + PLOT_W, hi);
  return (
    <rect
      x={left}
      y={TOP}
      width={Math.max(0, right - left)}
      height={PLOT_H}
      fill={fill}
      fillOpacity="0.16"
      stroke={fill}
      strokeOpacity="0.55"
      strokeWidth="1"
    />
  );
}

function HzBadge({
  x,
  y,
  hz,
  fill,
  text
}: {
  x: number;
  y: number;
  hz: number;
  fill: string;
  text: string;
}) {
  const label = formatHz(Math.round(hz));
  const width = Math.max(54, label.length * 7.4 + 14);
  const left = Math.min(Math.max(x - width / 2, LEFT + 4), LEFT + PLOT_W - width - 4);
  return (
    <g pointerEvents="none">
      <rect x={left} y={y} width={width} height={20} rx="5" fill={fill} />
      <text
        x={left + width / 2}
        y={y + 14.5}
        textAnchor="middle"
        fill={text}
        fontSize="11"
        fontWeight="700"
      >
        {label}
      </text>
    </g>
  );
}

function xOf(hz: number): number {
  const clamped = Math.min(MAX_HZ, Math.max(MIN_HZ, hz));
  const t = (Math.log10(clamped) - Math.log10(MIN_HZ)) / (Math.log10(MAX_HZ) - Math.log10(MIN_HZ));
  return LEFT + t * PLOT_W;
}

function yOf(db: number): number {
  const t = (MAX_DB - db) / (MAX_DB - MIN_DB);
  return TOP + t * PLOT_H;
}

function clampDb(db: number): number {
  return Math.min(MAX_DB, Math.max(MIN_DB, db));
}

function tickHz(hz: number): string {
  return hz >= 1000 ? `${hz / 1000}k` : String(hz);
}

function hzFromNorm(norm: number): number {
  const clamped = Math.min(1, Math.max(0, norm));
  const hz = 10 ** (Math.log10(MIN_HZ) + clamped * (Math.log10(MAX_HZ) - Math.log10(MIN_HZ)));
  return Math.round(hz * 10) / 10;
}
