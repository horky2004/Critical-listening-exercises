export const ZERO_MS_FLOOR = 0.5;
export const TARGET_GR_DB = 10;
export const THRESHOLD_MIN_DB = -60;
export const THRESHOLD_MAX_DB = 0;

export type CompressorParams = {
  ratio: number;
  attackMs: number;
  releaseMs: number;
  thresholdDb: number;
  kneeDb: number;
  outputGainDb: number;
};

export type CompressorTimingParams = Omit<CompressorParams, "thresholdDb" | "outputGainDb">;

export type PeakLevelAnalysis = {
  levelsDb: Float32Array;
  hopSamples: number;
  sampleRate: number;
};

/**
 * Pure TypeScript mirror of compressor-processor.js and C# DspProcessors.ApplyCompressor
 * for deterministic unit testing and DSP parity verification.
 */
export function processCompressorBuffer(
  left: Float32Array,
  right: Float32Array,
  sampleRate: number,
  params: CompressorParams
): { left: Float32Array; right: Float32Array } {
  const frames = Math.min(left.length, right.length);
  const outL = new Float32Array(frames);
  const outR = new Float32Array(frames);

  const ratio = Math.max(params.ratio, 1.0);
  const effAttackSec = Math.max(params.attackMs, ZERO_MS_FLOOR) / 1000.0;
  const effReleaseSec = Math.max(params.releaseMs, ZERO_MS_FLOOR) / 1000.0;
  const attackCoeff = Math.exp(-1.0 / (effAttackSec * sampleRate));
  const releaseCoeff = Math.exp(-1.0 / (effReleaseSec * sampleRate));
  const outLinear = 10 ** (params.outputGainDb / 20.0);
  const kneeDb = Math.max(params.kneeDb, 0.0);
  const halfKnee = kneeDb * 0.5;
  const invRatioMinusOne = 1.0 / ratio - 1.0;

  let envDb = 0.0;
  for (let i = 0; i < frames; i++) {
    const peak = Math.max(Math.abs(left[i]), Math.abs(right[i]));
    const levelDb = peak > 1e-6 ? 20.0 * Math.log10(peak) : -120.0;

    let gainReductionDb: number;
    if (kneeDb > 0.0 && levelDb > params.thresholdDb - halfKnee && levelDb < params.thresholdDb + halfKnee) {
      const delta = levelDb - params.thresholdDb + halfKnee;
      gainReductionDb = (invRatioMinusOne * (delta * delta)) / (2.0 * kneeDb);
    } else if (levelDb > params.thresholdDb) {
      gainReductionDb = invRatioMinusOne * (levelDb - params.thresholdDb);
    } else {
      gainReductionDb = 0.0;
    }

    if (gainReductionDb < envDb) {
      envDb = attackCoeff * envDb + (1.0 - attackCoeff) * gainReductionDb;
    } else {
      envDb = releaseCoeff * envDb + (1.0 - releaseCoeff) * gainReductionDb;
    }

    const gain = 10 ** (envDb / 20.0) * outLinear;
    outL[i] = left[i] * gain;
    outR[i] = right[i] * gain;
  }

  return { left: outL, right: outR };
}

/** Peak level in dB for each hop of a stereo-linked signal (max of |L|, |R|). */
export function extractPeakLevelsDb(
  left: Float32Array,
  right: Float32Array,
  hopSamples: number
): Float32Array {
  const frames = Math.min(left.length, right.length);
  const hop = Math.max(1, hopSamples | 0);
  const count = Math.max(1, Math.ceil(frames / hop));
  const levels = new Float32Array(count);
  for (let o = 0, i = 0; o < count; o++, i += hop) {
    const end = Math.min(frames, i + hop);
    let peak = 0;
    for (let j = i; j < end; j++) {
      const a = Math.abs(left[j] ?? 0);
      const b = Math.abs(right[j] ?? 0);
      if (a > peak) peak = a;
      if (b > peak) peak = b;
    }
    levels[o] = peak > 1e-6 ? 20 * Math.log10(peak) : -120;
  }
  return levels;
}

export function analyzeBufferPeaks(buffer: AudioBuffer): PeakLevelAnalysis {
  // Short hop so analysis matches the per-sample worklet envelope (1 ms hops overestimate transients).
  const hopSamples = 4;
  const left = buffer.getChannelData(0);
  const right = buffer.numberOfChannels > 1 ? buffer.getChannelData(1) : left;
  const maxFrames = Math.min(left.length, Math.round(buffer.sampleRate * 25));
  return {
    levelsDb: extractPeakLevelsDb(
      left.length > maxFrames ? left.subarray(0, maxFrames) : left,
      right.length > maxFrames ? right.subarray(0, maxFrames) : right,
      hopSamples
    ),
    hopSamples,
    sampleRate: buffer.sampleRate
  };
}

const GR_PERCENTILE = 0.92;

function envelopeGrSamples(
  analysis: PeakLevelAnalysis,
  params: CompressorParams
): Float32Array {
  const ratio = Math.max(params.ratio, 1);
  const hopSamples = Math.max(1, analysis.hopSamples);
  const sampleRate = Math.max(1, analysis.sampleRate);
  const effAttackSec = Math.max(params.attackMs, ZERO_MS_FLOOR) / 1000;
  const effReleaseSec = Math.max(params.releaseMs, ZERO_MS_FLOOR) / 1000;
  const attackCoeff = Math.exp(-hopSamples / (effAttackSec * sampleRate));
  const releaseCoeff = Math.exp(-hopSamples / (effReleaseSec * sampleRate));
  const kneeDb = Math.max(params.kneeDb, 0);
  const halfKnee = kneeDb * 0.5;
  const invRatioMinusOne = 1 / ratio - 1;
  const thresholdDb = params.thresholdDb;
  const levelsDb = analysis.levelsDb;
  const gr = new Float32Array(levelsDb.length);

  let envDb = 0;
  for (let i = 0; i < levelsDb.length; i++) {
    const levelDb = levelsDb[i] ?? -120;
    let gainReductionDb: number;
    if (kneeDb > 0 && levelDb > thresholdDb - halfKnee && levelDb < thresholdDb + halfKnee) {
      const delta = levelDb - thresholdDb + halfKnee;
      gainReductionDb = (invRatioMinusOne * (delta * delta)) / (2 * kneeDb);
    } else if (levelDb > thresholdDb) {
      gainReductionDb = invRatioMinusOne * (levelDb - thresholdDb);
    } else {
      gainReductionDb = 0;
    }

    if (gainReductionDb < envDb) {
      envDb = attackCoeff * envDb + (1 - attackCoeff) * gainReductionDb;
    } else {
      envDb = releaseCoeff * envDb + (1 - releaseCoeff) * gainReductionDb;
    }

    gr[i] = -envDb;
  }

  return gr;
}

function percentile(values: Float32Array, p: number): number {
  const n = values.length;
  if (n === 0) {
    return 0;
  }
  const sorted = Array.from(values);
  sorted.sort((a, b) => a - b);
  const idx = Math.min(n - 1, Math.max(0, Math.round(p * (n - 1))));
  return sorted[idx] ?? 0;
}

/**
 * Typical GR while the clip is actually playing (positive dB).
 * Ignores silence so a single peak does not set the threshold.
 */
export function peakGainReductionDb(
  analysis: PeakLevelAnalysis,
  params: CompressorParams
): number {
  const gr = envelopeGrSamples(analysis, params);
  const levels = analysis.levelsDb;
  const floor = Math.max(percentile(levels, 0.5), -60);
  const active: number[] = [];
  for (let i = 0; i < gr.length; i++) {
    if ((levels[i] ?? -120) >= floor) {
      active.push(gr[i] ?? 0);
    }
  }
  if (active.length === 0) {
    return percentile(gr, GR_PERCENTILE);
  }
  active.sort((a, b) => a - b);
  const idx = Math.min(active.length - 1, Math.max(0, Math.round(GR_PERCENTILE * (active.length - 1))));
  return active[idx] ?? 0;
}

/**
 * Binary-search a threshold so typical GR is about `targetGrDb` for this clip + timing.
 * Exact 10 dB is not required; attack/release make a closed-form inverse impossible.
 */
export function thresholdForTargetGr(
  analysis: PeakLevelAnalysis,
  params: CompressorTimingParams,
  targetGrDb = TARGET_GR_DB
): number {
  if (params.ratio <= 1.001 || analysis.levelsDb.length === 0) {
    return THRESHOLD_MAX_DB;
  }

  const probe = (thresholdDb: number) =>
    peakGainReductionDb(analysis, {
      ...params,
      thresholdDb,
      outputGainDb: 0
    });

  let lo = THRESHOLD_MIN_DB;
  let hi = THRESHOLD_MAX_DB;

  if (probe(lo) < targetGrDb) {
    return lo;
  }

  for (let i = 0; i < 14; i++) {
    const mid = (lo + hi) / 2;
    if (probe(mid) >= targetGrDb) {
      lo = mid;
    } else {
      hi = mid;
    }
  }

  return (lo + hi) / 2;
}
