using CriticalListeningLab.Api.Domain.Questions;

namespace CriticalListeningLab.Api.Features.Audio.Dsp;

/// <summary>
/// RBJ Audio EQ Cookbook biquad filtar - identicne jednadzbe kao Web Audio BiquadFilterNode
/// (peaking, highpass, lowpass, highshelf, lowshelf) za 1:1 paritet obrade i evaluacije.
/// </summary>
public readonly struct BiquadCoefficients(double b0, double b1, double b2, double a1, double a2)
{
    public double B0 { get; } = b0;
    public double B1 { get; } = b1;
    public double B2 { get; } = b2;
    public double A1 { get; } = a1;
    public double A2 { get; } = a2;

    public static BiquadCoefficients FromSpec(EqFilterSpec spec, double sampleRate)
    {
        var nyquist = sampleRate / 2.0;
        var f0 = Math.Clamp(spec.FrequencyHz, 1.0, nyquist - 1.0);
        var q = Math.Max(spec.Q, 0.05);
        var w0 = 2.0 * Math.PI * f0 / sampleRate;
        var cos0 = Math.Cos(w0);
        var sin0 = Math.Sin(w0);
        var alpha = sin0 / (2.0 * q);
        var a = Math.Pow(10.0, spec.GainDb / 40.0);

        double b0, b1, b2, a0, a1, a2;

        switch (spec.Type.ToLowerInvariant())
        {
            case EqFilterTypes.Peaking:
                b0 = 1.0 + alpha * a;
                b1 = -2.0 * cos0;
                b2 = 1.0 - alpha * a;
                a0 = 1.0 + alpha / a;
                a1 = -2.0 * cos0;
                a2 = 1.0 - alpha / a;
                break;

            case EqFilterTypes.HighPass:
                // Web Audio API uses Q in dB for highpass/lowpass, where linear Q_lin = 10^(Q_db/20).
                // For consistency between server DSP, evaluator, and client BiquadFilterNode, we use
                // standard Butterworth/RBJ Q directly as linear Q and convert when setting Web Audio Q if needed.
                // Using RBJ linear Q with Web Audio's formula: alpha = sin(w0) / (2 * Q).
                b0 = (1.0 + cos0) / 2.0;
                b1 = -(1.0 + cos0);
                b2 = (1.0 + cos0) / 2.0;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cos0;
                a2 = 1.0 - alpha;
                break;

            case EqFilterTypes.LowPass:
                b0 = (1.0 - cos0) / 2.0;
                b1 = 1.0 - cos0;
                b2 = (1.0 - cos0) / 2.0;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cos0;
                a2 = 1.0 - alpha;
                break;

            case EqFilterTypes.HighShelf:
            {
                // Web Audio spec highshelf uses fixed S=1 -> alpha_s = sin(w0)/2 * sqrt(2) = sin(w0)/sqrt(2),
                // matching Web Audio BiquadFilterNode exactly (where Q is ignored for shelf filters).
                var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * (sin0 / Math.Sqrt(2.0));
                b0 = a * ((a + 1.0) + (a - 1.0) * cos0 + twoSqrtAAlpha);
                b1 = -2.0 * a * ((a - 1.0) + (a + 1.0) * cos0);
                b2 = a * ((a + 1.0) + (a - 1.0) * cos0 - twoSqrtAAlpha);
                a0 = (a + 1.0) - (a - 1.0) * cos0 + twoSqrtAAlpha;
                a1 = 2.0 * ((a - 1.0) - (a + 1.0) * cos0);
                a2 = (a + 1.0) - (a - 1.0) * cos0 - twoSqrtAAlpha;
                break;
            }

            case EqFilterTypes.LowShelf:
            {
                var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * (sin0 / Math.Sqrt(2.0));
                b0 = a * ((a + 1.0) - (a - 1.0) * cos0 + twoSqrtAAlpha);
                b1 = 2.0 * a * ((a - 1.0) - (a + 1.0) * cos0);
                b2 = a * ((a + 1.0) - (a - 1.0) * cos0 - twoSqrtAAlpha);
                a0 = (a + 1.0) + (a - 1.0) * cos0 + twoSqrtAAlpha;
                a1 = -2.0 * ((a - 1.0) + (a + 1.0) * cos0);
                a2 = (a + 1.0) + (a - 1.0) * cos0 - twoSqrtAAlpha;
                break;
            }

            default:
                throw new InvalidOperationException($"Nepodrzan tip EQ filtra: {spec.Type}");
        }

        return new BiquadCoefficients(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
    }

    public double MagnitudeDb(double frequencyHz, double sampleRate)
    {
        var nyquist = sampleRate / 2.0;
        var freq = Math.Clamp(frequencyHz, 1.0, nyquist - 1.0);
        var w = 2.0 * Math.PI * freq / sampleRate;
        var cos1 = Math.Cos(w);
        var sin1 = Math.Sin(w);
        var cos2 = Math.Cos(2.0 * w);
        var sin2 = Math.Sin(2.0 * w);

        var numRe = B0 + B1 * cos1 + B2 * cos2;
        var numIm = -(B1 * sin1 + B2 * sin2);
        var denRe = 1.0 + A1 * cos1 + A2 * cos2;
        var denIm = -(A1 * sin1 + A2 * sin2);
        var mag2 = (numRe * numRe + numIm * numIm) / Math.Max(denRe * denRe + denIm * denIm, 1e-18);
        return 10.0 * Math.Log10(Math.Max(mag2, 1e-12));
    }

    public void ProcessInPlace(float[] samples)
    {
        double z1 = 0, z2 = 0;
        var b0 = B0;
        var b1 = B1;
        var b2 = B2;
        var a1 = A1;
        var a2 = A2;

        for (var i = 0; i < samples.Length; i++)
        {
            var x = (double)samples[i];
            var y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            samples[i] = (float)y;
        }
    }
}

public static class EqFrequencyResponse
{
    public const double ReferenceSampleRate = 44100.0;

    public static double[] LogSpace(double minHz, double maxHz, int count)
    {
        var start = Math.Log10(minHz);
        var end = Math.Log10(maxHz);
        var result = new double[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = Math.Pow(10.0, start + (end - start) * i / (count - 1));
        }

        return result;
    }

    public static double CombinedMagnitudeDb(
        IReadOnlyList<EqFilterSpec> filters,
        double frequencyHz,
        double sampleRate = ReferenceSampleRate)
    {
        double sum = 0;
        foreach (var filter in filters)
        {
            var c = BiquadCoefficients.FromSpec(filter, sampleRate);
            sum += c.MagnitudeDb(frequencyHz, sampleRate);
        }

        return sum;
    }

    public static (double RmsDb, double MaxDeviationHz, double MaxDeviationDb) CompareResponses(
        IReadOnlyList<EqFilterSpec> targetFilters,
        IReadOnlyList<EqFilterSpec> studentFilters,
        int samplePoints = 200,
        double minHz = 20.0,
        double maxHz = 20000.0)
    {
        var freqs = LogSpace(minHz, maxHz, samplePoints);
        double sumSq = 0;
        double maxAbs = -1;
        double maxHzPoint = 1000.0;
        double maxSigned = 0;

        foreach (var hz in freqs)
        {
            var targetDb = CombinedMagnitudeDb(targetFilters, hz);
            var studentDb = CombinedMagnitudeDb(studentFilters, hz);
            var diff = studentDb - targetDb;
            sumSq += diff * diff;
            var abs = Math.Abs(diff);
            if (abs > maxAbs)
            {
                maxAbs = abs;
                maxHzPoint = hz;
                maxSigned = diff;
            }
        }

        var rms = Math.Sqrt(sumSq / freqs.Length);
        return (Math.Round(rms, 3), Math.Round(maxHzPoint, 1), Math.Round(maxSigned, 2));
    }
}
