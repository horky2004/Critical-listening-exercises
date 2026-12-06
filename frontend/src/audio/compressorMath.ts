export const ZERO_MS_FLOOR = 0.5;

export type CompressorParams = {
  ratio: number;
  attackMs: number;
  releaseMs: number;
  thresholdDb: number;
  kneeDb: number;
  outputGainDb: number;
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
