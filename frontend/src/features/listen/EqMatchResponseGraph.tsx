import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { combinedMagnitudeDb, logFrequencyPoints, type EqFilterSpec } from "../../audio/peakingResponse";
import { formatGain, formatHz } from "../../lib/format";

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
const NODE_HIT = 18;

type DragKind = "node" | "q-lo" | "q-hi" | "q-alt";

type DragState = {
  index: number;
  kind: DragKind;
  pointerId: number;
  startQ: number;
  startY: number;
};

type Props = {
  studentFilters: readonly EqFilterSpec[];
  targetFilters?: readonly EqFilterSpec[];
  maxDeviationHz?: number;
  interactive?: boolean;
  locked?: boolean;
  activeIndex?: number;
  minHz?: number;
  maxHz?: number;
  minGainDb?: number;
  maxGainDb?: number;
  minQ?: number;
  maxQ?: number;
  onActiveIndexChange?: (index: number) => void;
  onChangeFilter?: (index: number, patch: Partial<EqFilterSpec>) => void;
};

export function EqMatchResponseGraph({
  studentFilters,
  targetFilters,
  maxDeviationHz,
  interactive = false,
  locked = false,
  activeIndex = 0,
  minHz = 20,
  maxHz = 20000,
  minGainDb = -18,
  maxGainDb = 18,
  minQ = 0.5,
  maxQ = 4,
  onActiveIndexChange,
  onChangeFilter
}: Props) {
  const plotW = WIDTH - LEFT - RIGHT;
  const plotH = HEIGHT - TOP - BOTTOM;
  const svgRef = useRef<SVGSVGElement>(null);
  const dragRef = useRef<DragState | null>(null);
  const filtersRef = useRef(studentFilters);
  const changeRef = useRef(onChangeFilter);
  const stopListenRef = useRef<(() => void) | null>(null);
  const [dragging, setDragging] = useState(false);
  const canEdit = interactive && !locked && Boolean(onChangeFilter);
  const qEditable = maxQ - minQ >= 0.05;
  const safeActive = Math.min(activeIndex, Math.max(0, studentFilters.length - 1));

  filtersRef.current = studentFilters;
  changeRef.current = onChangeFilter;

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

  const activeBand = studentFilters[safeActive];
  const activeQHandles =
    canEdit && qEditable && activeBand && canEditQ(activeBand)
      ? qHandleHz(activeBand.frequencyHz, activeBand.q)
      : null;

  function clientToView(clientX: number, clientY: number): { x: number; y: number } {
    const svg = svgRef.current;
    if (!svg) {
      return { x: 0, y: 0 };
    }
    const rect = svg.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) {
      return { x: 0, y: 0 };
    }
    return {
      x: ((clientX - rect.left) / rect.width) * WIDTH,
      y: ((clientY - rect.top) / rect.height) * HEIGHT
    };
  }

  function applyDrag(clientX: number, clientY: number) {
    const drag = dragRef.current;
    const change = changeRef.current;
    const band = drag ? filtersRef.current[drag.index] : undefined;
    if (!drag || !change || !band) {
      return;
    }
    const { x, y } = clientToView(clientX, clientY);
    if (drag.kind === "node") {
      const patch: Partial<EqFilterSpec> = {
        frequencyHz: clampHz(hzFromX(x, plotW), minHz, maxHz)
      };
      if (!isPass(band)) {
        patch.gainDb = clamp(roundGain(dbFromY(y, plotH)), minGainDb, maxGainDb);
      }
      change(drag.index, patch);
      return;
    }
    if (drag.kind === "q-alt") {
      const nextQ = clamp(drag.startQ + (drag.startY - y) / 36, minQ, maxQ);
      change(drag.index, { q: roundQ(nextQ) });
      return;
    }
    const handleHz = clampHz(hzFromX(x, plotW), minHz, maxHz);
    change(drag.index, { q: roundQ(qFromHandleHz(band.frequencyHz, handleHz, minQ, maxQ)) });
  }

  function endDrag() {
    stopListenRef.current?.();
    stopListenRef.current = null;
    if (!dragRef.current) {
      return;
    }
    dragRef.current = null;
    setDragging(false);
  }

  function startDrag(
    event: ReactPointerEvent<SVGElement>,
    index: number,
    kind: DragKind
  ) {
    if (!canEdit) {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    const band = studentFilters[index];
    if (!band) {
      return;
    }
    onActiveIndexChange?.(index);
    try {
      svgRef.current?.setPointerCapture(event.pointerId);
    } catch {
      /* synthetic pointer or unsupported capture */
    }
    dragRef.current = {
      index,
      kind,
      pointerId: event.pointerId,
      startQ: band.q,
      startY: clientToView(event.clientX, event.clientY).y
    };
    setDragging(true);
    const onMove = (moveEvent: PointerEvent | MouseEvent) => applyDrag(moveEvent.clientX, moveEvent.clientY);
    const onUp = (upEvent: PointerEvent | MouseEvent) => {
      applyDrag(upEvent.clientX, upEvent.clientY);
      endDrag();
    };
    stopListenRef.current?.();
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onUp);
    window.addEventListener("mousemove", onMove);
    window.addEventListener("mouseup", onUp);
    stopListenRef.current = () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("pointercancel", onUp);
      window.removeEventListener("mousemove", onMove);
      window.removeEventListener("mouseup", onUp);
    };
    applyDrag(event.clientX, event.clientY);
  }

  useEffect(() => {
    const svg = svgRef.current;
    if (!svg || !canEdit) {
      return;
    }
    const onWheel = (event: WheelEvent) => {
      const { x, y } = clientToView(event.clientX, event.clientY);
      const hit = nearestBand(studentFilters, x, y, plotW, plotH) ?? safeActive;
      const band = studentFilters[hit];
      if (!band || !canEditQ(band) || !qEditable) {
        return;
      }
      event.preventDefault();
      const step = event.deltaY > 0 ? -0.08 : 0.08;
      onActiveIndexChange?.(hit);
      changeRef.current?.(hit, { q: roundQ(clamp(band.q + step, minQ, maxQ)) });
    };
    svg.addEventListener("wheel", onWheel, { passive: false });
    return () => svg.removeEventListener("wheel", onWheel);
  }, [canEdit, minQ, maxQ, onActiveIndexChange, plotH, plotW, qEditable, safeActive, studentFilters]);

  return (
    <figure className="overflow-hidden rounded-2xl border border-[#2a2a2a] bg-[#1b1b1b] shadow-[0_12px_28px_rgba(21,32,51,0.18)]">
      <figcaption className="flex flex-wrap items-center justify-between gap-2 px-4 pt-3 text-xs sm:text-sm">
        <span className="font-semibold text-[#e6d25a]">Frekvencijski odziv (Moj EQ)</span>
        <div className="flex flex-wrap items-center gap-4 text-xs text-[#d8d8d8]">
          <span className="inline-flex items-center gap-1.5">
            <span className="inline-block h-2 w-4 rounded-full bg-[#e6d25a]" />
            Moj EQ
          </span>
          {targetLine && (
            <span className="inline-flex items-center gap-1.5">
              <span className="inline-block h-2 w-4 rounded-full bg-[#4ade80]" />
              Procesirani EQ
            </span>
          )}
          {maxDeviationHz != null && (
            <span className="text-[#f87171]">Maks. odstupanje: {formatHz(maxDeviationHz)}</span>
          )}
        </div>
      </figcaption>
      {canEdit && (
        <p className="px-4 pt-1 text-[11px] text-[#9a9a9a]">
          Povuci točku: frekvencija i gain · Kotačić ili bočne ručke: Q
        </p>
      )}
      <svg
        ref={svgRef}
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        role="img"
        aria-label="Frekvencijski odziv EQ filtara"
        className={`block h-auto w-full touch-none select-none ${canEdit ? "cursor-default" : ""}`}
        onPointerMove={(event) => {
          if (dragRef.current) {
            applyDrag(event.clientX, event.clientY);
          }
        }}
        onPointerUp={endDrag}
        onPointerCancel={endDrag}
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
          const cx = xOf(f.frequencyHz, plotW);
          const cy = yOf(nodeDb(f), plotH);
          const isActive = idx === safeActive;
          return (
            <g
              key={idx}
              role={canEdit ? "button" : undefined}
              aria-label={`EQ pojas ${idx + 1}, ${formatHz(f.frequencyHz)}${isPass(f) ? "" : `, ${formatGain(f.gainDb)}`}`}
              className={canEdit ? (dragging && isActive ? "cursor-grabbing" : "cursor-grab") : undefined}
              onPointerDown={(event) =>
                startDrag(event, idx, event.altKey && canEditQ(f) && qEditable ? "q-alt" : "node")
              }
              onDoubleClick={(event) => {
                if (!canEdit || isPass(f)) {
                  return;
                }
                event.preventDefault();
                onChangeFilter?.(idx, { gainDb: 0 });
              }}
            >
              <circle cx={cx} cy={cy} r={NODE_HIT} fill="transparent" />
              <circle
                cx={cx}
                cy={cy}
                r={isActive ? 8 : 6}
                fill="#1b1b1b"
                stroke={isActive ? "#fff4a8" : "#f3e27a"}
                strokeWidth={isActive ? 2.4 : 2}
              />
              <circle cx={cx} cy={cy} r="2.2" fill="#f3e27a" />
              <text
                x={cx}
                y={cy - 14}
                textAnchor="middle"
                fill="#f3e27a"
                fontSize="11"
                fontWeight="700"
              >
                {idx + 1}
              </text>
            </g>
          );
        })}

        {activeQHandles && activeBand && (
          <g>
            <line
              x1={xOf(activeQHandles.lo, plotW)}
              x2={xOf(activeQHandles.hi, plotW)}
              y1={yOf(nodeDb(activeBand), plotH)}
              y2={yOf(nodeDb(activeBand), plotH)}
              stroke="#f3e27a"
              strokeOpacity="0.45"
              strokeWidth="1.4"
              strokeDasharray="3 3"
              pointerEvents="none"
            />
            {(["q-lo", "q-hi"] as const).map((kind) => {
              const hz = kind === "q-lo" ? activeQHandles.lo : activeQHandles.hi;
              const cx = xOf(hz, plotW);
              const cy = yOf(nodeDb(activeBand), plotH);
              return (
                <g
                  key={kind}
                  className="cursor-ew-resize"
                  onPointerDown={(event) => startDrag(event, safeActive, kind)}
                >
                  <circle cx={cx} cy={cy} r="12" fill="transparent" />
                  <rect
                    x={cx - 5}
                    y={cy - 5}
                    width="10"
                    height="10"
                    rx="2"
                    transform={`rotate(45 ${cx} ${cy})`}
                    fill="#1b1b1b"
                    stroke="#f3e27a"
                    strokeWidth="1.6"
                  />
                </g>
              );
            })}
          </g>
        )}

        {dragging && activeBand && (
          <ValueBadge
            x={xOf(activeBand.frequencyHz, plotW)}
            y={yOf(nodeDb(activeBand), plotH)}
            band={activeBand}
          />
        )}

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

function ValueBadge({ x, y, band }: { x: number; y: number; band: EqFilterSpec }) {
  const qPart = canEditQ(band) ? ` · Q ${band.q.toFixed(2)}` : "";
  const gainPart = isPass(band) ? "" : ` · ${formatGain(band.gainDb)}`;
  const label = `${formatHz(band.frequencyHz)}${gainPart}${qPart}`;
  const width = Math.min(220, Math.max(86, label.length * 6.4 + 16));
  const left = Math.min(Math.max(x - width / 2, LEFT + 4), LEFT + (WIDTH - LEFT - RIGHT) - width - 4);
  const top = Math.max(TOP + 6, y - 38);
  return (
    <g pointerEvents="none">
      <rect x={left} y={top} width={width} height="20" rx="5" fill="#e6d25a" />
      <text
        x={left + width / 2}
        y={top + 14}
        textAnchor="middle"
        fill="#1b1b1b"
        fontSize="11"
        fontWeight="700"
      >
        {label}
      </text>
    </g>
  );
}

function isPass(filter: EqFilterSpec): boolean {
  return filter.type === "highpass" || filter.type === "lowpass";
}

function canEditQ(filter: EqFilterSpec): boolean {
  return filter.type !== "lowshelf" && filter.type !== "highshelf";
}

function nodeDb(filter: EqFilterSpec): number {
  return isPass(filter) ? -3 : clampDb(filter.gainDb);
}

function qHandleHz(frequencyHz: number, q: number): { lo: number; hi: number } {
  const octaves = 0.5 / Math.max(q, 0.05);
  const factor = 2 ** octaves;
  return {
    lo: Math.max(MIN_HZ, frequencyHz / factor),
    hi: Math.min(MAX_HZ, frequencyHz * factor)
  };
}

function qFromHandleHz(centerHz: number, handleHz: number, minQ: number, maxQ: number): number {
  const ratio = Math.max(handleHz, centerHz) / Math.max(1, Math.min(handleHz, centerHz));
  const octaves = Math.log2(Math.max(ratio, 1.02));
  return clamp(0.5 / octaves, minQ, maxQ);
}

function nearestBand(
  filters: readonly EqFilterSpec[],
  x: number,
  y: number,
  plotW: number,
  plotH: number
): number | null {
  let best = -1;
  let bestDist = NODE_HIT;
  filters.forEach((filter, index) => {
    const dist = Math.hypot(x - xOf(filter.frequencyHz, plotW), y - yOf(nodeDb(filter), plotH));
    if (dist < bestDist) {
      bestDist = dist;
      best = index;
    }
  });
  return best >= 0 ? best : null;
}

function xOf(hz: number, plotW: number): number {
  const clamped = Math.min(MAX_HZ, Math.max(MIN_HZ, hz));
  const t = (Math.log10(clamped) - Math.log10(MIN_HZ)) / (Math.log10(MAX_HZ) - Math.log10(MIN_HZ));
  return LEFT + t * plotW;
}

function hzFromX(x: number, plotW: number): number {
  const t = Math.min(1, Math.max(0, (x - LEFT) / plotW));
  return 10 ** (Math.log10(MIN_HZ) + t * (Math.log10(MAX_HZ) - Math.log10(MIN_HZ)));
}

function yOf(db: number, plotH: number): number {
  const t = (MAX_DB - db) / (MAX_DB - MIN_DB);
  return TOP + t * plotH;
}

function dbFromY(y: number, plotH: number): number {
  const t = Math.min(1, Math.max(0, (y - TOP) / plotH));
  return MAX_DB - t * (MAX_DB - MIN_DB);
}

function clampDb(db: number): number {
  return Math.min(MAX_DB, Math.max(MIN_DB, db));
}

function clampHz(hz: number, minHz: number, maxHz: number): number {
  return Math.round(Math.min(maxHz, Math.max(minHz, hz)));
}

function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value));
}

function roundGain(db: number): number {
  return Math.round(db * 10) / 10;
}

function roundQ(q: number): number {
  return Math.round(q * 100) / 100;
}
