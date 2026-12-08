import { describe, expect, it } from "vitest";
import {
  extractPeakLevelsDb,
  peakGainReductionDb,
  processCompressorBuffer,
  thresholdForTargetGr,
  ZERO_MS_FLOOR
} from "./compressorMath";

describe("compressorMath (1:1 parity with C# DspProcessors.ApplyCompressor)", () => {
  it("handles 0 ms attack floor identically to backend without NaNs", () => {
    expect(ZERO_MS_FLOOR).toBe(0.5);

    const sr = 48000;
    const left = new Float32Array(256);
    const right = new Float32Array(256);
    for (let i = 0; i < 256; i++) {
      left[i] = i < 128 ? 0.5 : 0.05;
      right[i] = left[i];
    }

    const res = processCompressorBuffer(left, right, sr, {
      ratio: 4,
      attackMs: 0,
      releaseMs: 50,
      thresholdDb: -18,
      kneeDb: 3,
      outputGainDb: 0
    });

    for (let i = 0; i < 256; i++) {
      expect(Number.isFinite(res.left[i])).toBe(true);
      expect(Number.isFinite(res.right[i])).toBe(true);
    }

    // Matches C# ExpandedPhaseF_Tests deterministic vector
    expect(res.left[127]).toBeGreaterThan(0.17);
    expect(res.left[127]).toBeLessThan(0.19);
    expect(res.left[255] / 0.05).toBeGreaterThan(res.left[128] / 0.05);
  });

  it("applies outputGainDb purely as linear makeup gain", () => {
    const sr = 48000;
    const left = new Float32Array(64).fill(0.05);
    const right = new Float32Array(64).fill(0.05);

    const unity = processCompressorBuffer(left, right, sr, {
      ratio: 4,
      attackMs: 10,
      releaseMs: 150,
      thresholdDb: -18,
      kneeDb: 0,
      outputGainDb: 0
    });
    const boosted = processCompressorBuffer(left, right, sr, {
      ratio: 4,
      attackMs: 10,
      releaseMs: 150,
      thresholdDb: -18,
      kneeDb: 0,
      outputGainDb: 6
    });

    expect(boosted.left[32] / unity.left[32]).toBeCloseTo(10 ** (6 / 20), 4);
  });
});

describe("thresholdForTargetGr", () => {
  it("aims for about 10 dB peak GR on a loud sustained tone", () => {
    const sr = 48000;
    const frames = sr;
    const left = new Float32Array(frames).fill(0.5);
    const right = new Float32Array(frames).fill(0.5);
    const analysis = {
      levelsDb: extractPeakLevelsDb(left, right, 48),
      hopSamples: 48,
      sampleRate: sr
    };
    const timing = { ratio: 4, attackMs: 10, releaseMs: 50, kneeDb: 3 };
    const thresholdDb = thresholdForTargetGr(analysis, timing, 10);
    const gr = peakGainReductionDb(analysis, { ...timing, thresholdDb, outputGainDb: 0 });

    expect(thresholdDb).toBeGreaterThan(-40);
    expect(thresholdDb).toBeLessThan(-6);
    expect(gr).toBeGreaterThan(8);
    expect(gr).toBeLessThan(12);
  });

  it("lowers threshold when ratio is smaller so GR stays in the same ballpark", () => {
    const sr = 48000;
    const left = new Float32Array(sr).fill(0.5);
    const right = new Float32Array(sr).fill(0.5);
    const analysis = {
      levelsDb: extractPeakLevelsDb(left, right, 48),
      hopSamples: 48,
      sampleRate: sr
    };
    const t2 = thresholdForTargetGr(analysis, { ratio: 2, attackMs: 1, releaseMs: 50, kneeDb: 3 });
    const t8 = thresholdForTargetGr(analysis, { ratio: 8, attackMs: 1, releaseMs: 50, kneeDb: 3 });
    expect(t2).toBeLessThan(t8);
  });

  it("lowers threshold for slower attack on a short transient", () => {
    const sr = 48000;
    const left = new Float32Array(sr);
    const right = new Float32Array(sr);
    for (let i = 0; i < sr; i += 2400) {
      const end = Math.min(sr, i + 480);
      for (let j = i; j < end; j++) {
        left[j] = 0.9;
        right[j] = 0.9;
      }
    }
    const analysis = {
      levelsDb: extractPeakLevelsDb(left, right, 48),
      hopSamples: 48,
      sampleRate: sr
    };
    const fast = thresholdForTargetGr(analysis, { ratio: 4, attackMs: 1, releaseMs: 50, kneeDb: 3 });
    const slow = thresholdForTargetGr(analysis, { ratio: 4, attackMs: 100, releaseMs: 50, kneeDb: 3 });
    expect(slow).toBeLessThan(fast);
  });
});
