import { describe, expect, it } from "vitest";
import {
  combinedMagnitudeDb,
  compareEqResponses,
  filterMagnitudeDb,
  type EqFilterSpec
} from "./peakingResponse";

describe("peakingResponse / generalized RBJ biquad responses", () => {
  it("computes accurate Butterworth highpass and lowpass responses matching C# BiquadCoefficients", () => {
    const hpf: EqFilterSpec = { type: "highpass", frequencyHz: 200, gainDb: 0, q: Math.SQRT1_2 };
    expect(filterMagnitudeDb(200, hpf)).toBeCloseTo(-3.01, 1);
    expect(filterMagnitudeDb(4000, hpf)).toBeCloseTo(0, 1);
    expect(filterMagnitudeDb(40, hpf)).toBeLessThan(-25);

    const lpf: EqFilterSpec = { type: "lowpass", frequencyHz: 2000, gainDb: 0, q: Math.SQRT1_2 };
    expect(filterMagnitudeDb(2000, lpf)).toBeCloseTo(-3.01, 1);
    expect(filterMagnitudeDb(100, lpf)).toBeCloseTo(0, 1);
  });

  it("computes accurate shelf and peaking responses", () => {
    const hs: EqFilterSpec = { type: "highshelf", frequencyHz: 4000, gainDb: 6, q: 0.707 };
    expect(filterMagnitudeDb(100, hs)).toBeCloseTo(0, 1);
    expect(filterMagnitudeDb(15000, hs)).toBeGreaterThan(5.6);

    const ls: EqFilterSpec = { type: "lowshelf", frequencyHz: 200, gainDb: -6, q: 0.707 };
    expect(filterMagnitudeDb(20, ls)).toBeLessThan(-5.7);
    expect(filterMagnitudeDb(4000, ls)).toBeCloseTo(0, 1);

    const bell: EqFilterSpec = { type: "peaking", frequencyHz: 1000, gainDb: 9, q: 2.0 };
    expect(filterMagnitudeDb(1000, bell)).toBeCloseTo(9, 2);
  });

  it("sums filters in dB and compares responses with 0 RMS for identical specs", () => {
    const filters: EqFilterSpec[] = [
      { type: "peaking", frequencyHz: 1000, gainDb: 6, q: 1.4 },
      { type: "highshelf", frequencyHz: 5000, gainDb: -4, q: 0.707 }
    ];
    expect(combinedMagnitudeDb(1000, filters)).toBeCloseTo(
      filterMagnitudeDb(1000, filters[0]) + filterMagnitudeDb(1000, filters[1]),
      6
    );
    const cmp = compareEqResponses(filters, filters);
    expect(cmp.rmsDb).toBe(0);
    expect(cmp.maxDeviationDb).toBe(0);
  });
});
