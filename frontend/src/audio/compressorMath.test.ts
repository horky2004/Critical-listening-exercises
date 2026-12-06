import { describe, expect, it } from "vitest";
import { processCompressorBuffer, ZERO_MS_FLOOR } from "./compressorMath";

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
