const SAMPLE_RATE = 44100;

export type EqFilterType = "highpass" | "lowpass" | "peaking" | "highshelf" | "lowshelf";

export type EqFilterSpec = {
  type: EqFilterType;
  frequencyHz: number;
  gainDb: number;
  q: number;
};

/**
 * RBJ biquad magnitude response in dB, 1:1 identical to C# BiquadCoefficients.FromSpec
 * and Web Audio BiquadFilterNode (with linear Q mapped to dB for highpass/lowpass).
 */
export function filterMagnitudeDb(
  frequencyHz: number,
  filter: EqFilterSpec,
  sampleRate = SAMPLE_RATE
): number {
  const nyquist = sampleRate / 2;
  const freq = Math.min(Math.max(frequencyHz, 1), nyquist - 1);
  const f0 = Math.min(Math.max(filter.frequencyHz, 1), nyquist - 1);
  const q = Math.max(filter.q, 0.05);
  const w0 = (2 * Math.PI * f0) / sampleRate;
  const cos0 = Math.cos(w0);
  const sin0 = Math.sin(w0);
  const alpha = sin0 / (2 * q);
  const A = 10 ** (filter.gainDb / 40);

  let b0: number;
  let b1: number;
  let b2: number;
  let a0: number;
  let a1: number;
  let a2: number;

  switch (filter.type) {
    case "peaking":
      b0 = 1 + alpha * A;
      b1 = -2 * cos0;
      b2 = 1 - alpha * A;
      a0 = 1 + alpha / A;
      a1 = -2 * cos0;
      a2 = 1 - alpha / A;
      break;
    case "highpass":
      b0 = (1 + cos0) / 2;
      b1 = -(1 + cos0);
      b2 = (1 + cos0) / 2;
      a0 = 1 + alpha;
      a1 = -2 * cos0;
      a2 = 1 - alpha;
      break;
    case "lowpass":
      b0 = (1 - cos0) / 2;
      b1 = 1 - cos0;
      b2 = (1 - cos0) / 2;
      a0 = 1 + alpha;
      a1 = -2 * cos0;
      a2 = 1 - alpha;
      break;
    case "highshelf": {
      const twoSqrtAAlpha = 2 * Math.sqrt(A) * (sin0 / Math.SQRT2);
      b0 = A * (A + 1 + (A - 1) * cos0 + twoSqrtAAlpha);
      b1 = -2 * A * (A - 1 + (A + 1) * cos0);
      b2 = A * (A + 1 + (A - 1) * cos0 - twoSqrtAAlpha);
      a0 = A + 1 - (A - 1) * cos0 + twoSqrtAAlpha;
      a1 = 2 * (A - 1 - (A + 1) * cos0);
      a2 = A + 1 - (A - 1) * cos0 - twoSqrtAAlpha;
      break;
    }
    case "lowshelf": {
      const twoSqrtAAlpha = 2 * Math.sqrt(A) * (sin0 / Math.SQRT2);
      b0 = A * (A + 1 - (A - 1) * cos0 + twoSqrtAAlpha);
      b1 = 2 * A * (A - 1 - (A + 1) * cos0);
      b2 = A * (A + 1 - (A - 1) * cos0 - twoSqrtAAlpha);
      a0 = A + 1 + (A - 1) * cos0 + twoSqrtAAlpha;
      a1 = -2 * (A - 1 + (A + 1) * cos0);
      a2 = A + 1 + (A - 1) * cos0 - twoSqrtAAlpha;
      break;
    }
  }

  const B0 = b0 / a0;
  const B1 = b1 / a0;
  const B2 = b2 / a0;
  const A1 = a1 / a0;
  const A2 = a2 / a0;

  const w = (2 * Math.PI * freq) / sampleRate;
  const cos1 = Math.cos(w);
  const sin1 = Math.sin(w);
  const cos2 = Math.cos(2 * w);
  const sin2 = Math.sin(2 * w);

  const numRe = B0 + B1 * cos1 + B2 * cos2;
  const numIm = -(B1 * sin1 + B2 * sin2);
  const denRe = 1 + A1 * cos1 + A2 * cos2;
  const denIm = -(A1 * sin1 + A2 * sin2);
  const mag2 = (numRe * numRe + numIm * numIm) / Math.max(denRe * denRe + denIm * denIm, 1e-18);
  return 10 * Math.log10(Math.max(mag2, 1e-12));
}

export function peakingMagnitudeDb(
  frequencyHz: number,
  band: { frequencyHz: number; gainDb: number; q: number }
): number {
  return filterMagnitudeDb(frequencyHz, {
    type: "peaking",
    frequencyHz: band.frequencyHz,
    gainDb: band.gainDb,
    q: band.q
  });
}

export function combinedMagnitudeDb(
  frequencyHz: number,
  filters: readonly EqFilterSpec[],
  sampleRate = SAMPLE_RATE
): number {
  let sum = 0;
  for (const f of filters) {
    sum += filterMagnitudeDb(frequencyHz, f, sampleRate);
  }
  return sum;
}

export function compareEqResponses(
  targetFilters: readonly EqFilterSpec[],
  studentFilters: readonly EqFilterSpec[],
  samplePoints = 200,
  minHz = 20,
  maxHz = 20000
): { rmsDb: number; maxDeviationHz: number; maxDeviationDb: number } {
  const freqs = logFrequencyPoints(minHz, maxHz, samplePoints);
  let sumSq = 0;
  let maxAbs = -1;
  let maxHzPoint = 1000;
  let maxSigned = 0;

  for (const hz of freqs) {
    const diff = combinedMagnitudeDb(hz, studentFilters) - combinedMagnitudeDb(hz, targetFilters);
    sumSq += diff * diff;
    const abs = Math.abs(diff);
    if (abs > maxAbs) {
      maxAbs = abs;
      maxHzPoint = hz;
      maxSigned = diff;
    }
  }

  return {
    rmsDb: Number(Math.sqrt(sumSq / freqs.length).toFixed(3)),
    maxDeviationHz: Number(maxHzPoint.toFixed(1)),
    maxDeviationDb: Number(maxSigned.toFixed(2))
  };
}

export function logFrequencyPoints(fromHz: number, toHz: number, count: number): number[] {
  const start = Math.log10(fromHz);
  const end = Math.log10(toHz);
  return Array.from({ length: count }, (_, index) => 10 ** (start + ((end - start) * index) / (count - 1)));
}
