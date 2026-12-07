import { describe, expect, it } from "vitest";
import { formatCursorHz, freqToNorm, normToFreq, toleranceWidthFraction } from "./EqFrequencySweepQuestion";

describe("EqFrequencySweepQuestion log-frequency scale helpers", () => {
  it("maps 20 Hz to 0 and 20000 Hz to 1, clamping outside bounds", () => {
    expect(freqToNorm(20)).toBe(0);
    expect(freqToNorm(20000)).toBe(1);
    expect(freqToNorm(5)).toBe(0);
    expect(freqToNorm(40000)).toBe(1);

    expect(normToFreq(0)).toBe(20);
    expect(normToFreq(1)).toBe(20000);
    expect(normToFreq(-0.25)).toBe(20);
    expect(normToFreq(1.5)).toBe(20000);
  });

  it("round-trips frequencies across the audible spectrum accurately", () => {
    const samples = [20, 40, 80, 125, 250, 440, 1000, 2500, 6300, 12500, 20000];
    for (const hz of samples) {
      const roundTripped = normToFreq(freqToNorm(hz));
      expect(roundTripped).toBeCloseTo(hz, 1);
    }
  });

  it("gives every octave identical visual width", () => {
    const octave100To200 = freqToNorm(200) - freqToNorm(100);
    const octave1kTo2k = freqToNorm(2000) - freqToNorm(1000);
    const octave5kTo10k = freqToNorm(10000) - freqToNorm(5000);
    const octave40To80 = freqToNorm(80) - freqToNorm(40);

    expect(octave1kTo2k).toBeCloseTo(octave100To200, 10);
    expect(octave5kTo10k).toBeCloseTo(octave100To200, 10);
    expect(octave40To80).toBeCloseTo(octave100To200, 10);
  });

  it("keeps toleranceWidthFraction constant regardless of frequency", () => {
    const toleranceOctaves = 0.5;
    const widthFraction = toleranceWidthFraction(toleranceOctaves);
    const factor = 2 ** toleranceOctaves;

    for (const centerHz of [100, 500, 1000, 4000, 8000]) {
      const spanAtFreq = freqToNorm(centerHz * factor) - freqToNorm(centerHz / factor);
      expect(spanAtFreq).toBeCloseTo(widthFraction, 10);
    }

    expect(toleranceWidthFraction(0.25)).toBeCloseTo(widthFraction / 2, 10);
  });

  it("formats the cursor frequency as Hz below 1 kHz and kHz above", () => {
    expect(formatCursorHz(20)).toBe("20 Hz");
    expect(formatCursorHz(847.4)).toBe("847 Hz");
    expect(formatCursorHz(1000)).toBe("1 kHz");
    expect(formatCursorHz(2347.3)).toBe("2.35 kHz");
    expect(formatCursorHz(12500)).toBe("12.5 kHz");
    expect(formatCursorHz(20000)).toBe("20 kHz");
  });
});
