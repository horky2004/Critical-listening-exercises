import type { MouseEvent } from "react";

const WIDTH = 800;
const HEIGHT = 200;
const LEFT = 18;
const RIGHT = 18;
const TOP = 18;
const BOTTOM = 36;
const PLOT_W = WIDTH - LEFT - RIGHT;
const PLOT_H = HEIGHT - TOP - BOTTOM;
const TICKS = [-100, -50, 0, 50, 100];

type StereoFieldGraphProps = {
  hoverPan?: number | null;
  studentPan?: number | null;
  targetPan?: number | null;
  tolerancePan: number;
  locked?: boolean;
  isCorrect?: boolean;
  onHoverPan?: (pan: number | null) => void;
  onPickPan?: (pan: number) => void;
};

export function StereoFieldGraph({
  hoverPan = null,
  studentPan = null,
  targetPan = null,
  tolerancePan,
  locked = false,
  isCorrect,
  onHoverPan,
  onPickPan
}: StereoFieldGraphProps) {
  const canPick = !locked;
  const previewPan = !locked ? hoverPan : null;

  function panFromPlotEvent(event: MouseEvent<SVGRectElement>): number {
    const rect = event.currentTarget.getBoundingClientRect();
    if (rect.width <= 0) {
      return 0;
    }
    const t = Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width));
    return Math.round(t * 200 - 100);
  }

  return (
    <figure className="overflow-hidden rounded-2xl border border-[#2a2a2a] bg-[#1b1b1b] shadow-[0_12px_28px_rgba(21,32,51,0.18)]">
      <figcaption className="flex items-center justify-between px-4 pt-3 text-sm">
        <span className="font-semibold text-[#e6d25a]">
          {canPick ? "Odaberi poziciju" : "Stereo polje"}
        </span>
        <span className={`tabular font-medium ${previewPan != null ? "text-[#3ee0c6]" : "text-[#d8d8d8]"}`}>
          {locked && studentPan != null
            ? formatPan(studentPan)
            : previewPan != null
              ? formatPan(previewPan)
              : canPick
                ? "Klikni na graf"
                : null}
        </span>
      </figcaption>
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        role={canPick ? "presentation" : "img"}
        aria-label="Stereo polje od -100 do +100"
        className="block h-auto w-full select-none"
      >
        <rect x={LEFT} y={TOP} width={PLOT_W} height={PLOT_H} fill="#141414" />
        {TICKS.map((tick) => (
          <line
            key={tick}
            x1={xOf(tick)}
            x2={xOf(tick)}
            y1={TOP}
            y2={TOP + PLOT_H}
            stroke={tick === 0 ? "#5c5c5c" : "#2e2e2e"}
            strokeWidth={tick === 0 ? 1.4 : 1}
          />
        ))}
        <line
          x1={LEFT}
          x2={LEFT + PLOT_W}
          y1={TOP + PLOT_H / 2}
          y2={TOP + PLOT_H / 2}
          stroke="#2e2e2e"
          strokeWidth="1"
        />

        {previewPan != null && <ToleranceBand centerPan={previewPan} tolerancePan={tolerancePan} fill="#3ee0c6" />}
        {locked && studentPan != null && (
          <ToleranceBand
            centerPan={studentPan}
            tolerancePan={tolerancePan}
            fill={isCorrect === false ? "#f06a6a" : "#3dd68c"}
          />
        )}

        {locked && targetPan != null && (
          <line
            x1={xOf(targetPan)}
            x2={xOf(targetPan)}
            y1={TOP}
            y2={TOP + PLOT_H}
            stroke="#3dd68c"
            strokeWidth="2"
            pointerEvents="none"
          />
        )}

        {TICKS.map((tick) => (
          <text
            key={`l-${tick}`}
            x={xOf(tick)}
            y={HEIGHT - 12}
            textAnchor="middle"
            fill="#9a9a9a"
            fontSize="11"
          >
            {tickLabel(tick)}
          </text>
        ))}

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
            onHoverPan?.(panFromPlotEvent(event));
          }}
          onMouseLeave={() => onHoverPan?.(null)}
          onClick={(event) => {
            if (!canPick) {
              return;
            }
            onPickPan?.(panFromPlotEvent(event));
          }}
        />

        {previewPan != null && (
          <>
            <line
              x1={xOf(previewPan)}
              x2={xOf(previewPan)}
              y1={TOP}
              y2={TOP + PLOT_H}
              stroke="#3ee0c6"
              strokeWidth="1.5"
              pointerEvents="none"
            />
            <PanBadge pan={previewPan} fill="#3ee0c6" text="#06231d" />
          </>
        )}

        {locked && studentPan != null && (
          <>
            <line
              x1={xOf(studentPan)}
              x2={xOf(studentPan)}
              y1={TOP}
              y2={TOP + PLOT_H}
              stroke="#f5b942"
              strokeWidth="3"
              pointerEvents="none"
            />
            <PanBadge pan={studentPan} fill="#f5b942" text="#080a0e" />
          </>
        )}
      </svg>
    </figure>
  );
}

export function formatPan(pan: number): string {
  if (pan === 0) {
    return "0 (Centar)";
  }
  return pan < 0 ? `${pan} (Lijevo)` : `+${pan} (Desno)`;
}

function ToleranceBand({
  centerPan,
  tolerancePan,
  fill
}: {
  centerPan: number;
  tolerancePan: number;
  fill: string;
}) {
  const lo = xOf(centerPan - tolerancePan);
  const hi = xOf(centerPan + tolerancePan);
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

function PanBadge({ pan, fill, text }: { pan: number; fill: string; text: string }) {
  const label = formatPan(pan);
  const width = Math.max(72, label.length * 7.2 + 16);
  const left = Math.min(Math.max(xOf(pan) - width / 2, LEFT + 4), LEFT + PLOT_W - width - 4);
  return (
    <g pointerEvents="none">
      <rect x={left} y={TOP + 8} width={width} height={20} rx="5" fill={fill} />
      <text
        x={left + width / 2}
        y={TOP + 22.5}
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

function xOf(pan: number): number {
  const clamped = Math.min(100, Math.max(-100, pan));
  return LEFT + ((clamped + 100) / 200) * PLOT_W;
}

function tickLabel(tick: number): string {
  if (tick === 0) {
    return "C";
  }
  if (tick === -100) {
    return "L";
  }
  if (tick === 100) {
    return "R";
  }
  return tick > 0 ? `+${tick}` : String(tick);
}
