using CriticalListeningLab.Api.Domain.Questions;

namespace CriticalListeningLab.Api.Features.Audio.Dsp;

/// <summary>
/// Deterministicki C# DSP procesori za server-side generiranje ciljnih audio zadataka.
/// Nema automatske normalizacije ni limitera; headroom se rjesava fiksnim atenuacijama.
/// </summary>
public static class DspProcessors
{
    /// <summary>
    /// Minimalno vrijeme reakcije za 0 ms attack/release u EX07 (identicno u AudioWorkletu).
    /// </summary>
    public const double ZeroMsFloorMs = 0.5;

    public static double DbToLinear(double db) => Math.Pow(10.0, db / 20.0);

    public static StereoPcmBuffer ApplyEqBands(
        StereoPcmBuffer source,
        IReadOnlyList<EqFilterSpec> bands,
        double masterTrimDb = 0.0)
    {
        var output = source.Copy();
        foreach (var band in bands)
        {
            var coeffs = BiquadCoefficients.FromSpec(band, output.SampleRate);
            coeffs.ProcessInPlace(output.Left);
            coeffs.ProcessInPlace(output.Right);
        }

        if (masterTrimDb != 0.0)
        {
            ScaleInPlace(output, (float)DbToLinear(masterTrimDb));
        }

        return output;
    }

    /// <summary>
    /// EX03: Mono konverzija (L+R)/2 i equal-power panning (cos/sin) identican Web Audio StereoPannerNode.
    /// pan: -100 (hard left), 0 (center), +100 (hard right).
    /// </summary>
    public static StereoPcmBuffer ApplyStereoPan(StereoPcmBuffer source, double panMinus100To100)
    {
        var clamped = Math.Clamp(panMinus100To100, -100.0, 100.0);
        var x = (clamped + 100.0) / 200.0; // [0, 1]
        var gainL = (float)Math.Cos(x * Math.PI * 0.5);
        var gainR = (float)Math.Sin(x * Math.PI * 0.5);

        var left = new float[source.FrameCount];
        var right = new float[source.FrameCount];
        for (var i = 0; i < source.FrameCount; i++)
        {
            var mono = 0.5f * (source.Left[i] + source.Right[i]);
            left[i] = mono * gainL;
            right[i] = mono * gainR;
        }

        return new StereoPcmBuffer(left, right, source.SampleRate);
    }

    /// <summary>
    /// Fiksna headroom atenuacija (-12 dB) za EX04 tako da i +12 dB boost ne klipa na 0 dBFS.
    /// Primjenjuje se jednako na izvorni (dry) i ciljni (target) signal.
    /// </summary>
    public const double GainDifferenceReferencePadDb = -12.0;

    /// <summary>
    /// Simetricna headroom atenuacija (-6 dB) za EX01/EX02 i EX05 kako veliki EQ boost ne bi klipao.
    /// </summary>
    public const double EqReferencePadDb = -6.0;

    /// <summary>
    /// Fiksna headroom atenuacija (-12 dB = -20*log10(4)) pri sumiranju 4 stema u EX08.
    /// </summary>
    public const double RoughMixSummingHeadroomDb = -12.0;

    /// <summary>
    /// EX04: Cista promjena glasnoce u dB bez normalizacije (s opcionalnim headroom padom).
    /// </summary>
    public static StereoPcmBuffer ApplyGainDifference(
        StereoPcmBuffer source,
        double gainDb,
        double referencePadDb = 0.0)
    {
        var output = source.Copy();
        var linear = (float)DbToLinear(gainDb + referencePadDb);
        ScaleInPlace(output, linear);
        return output;
    }

    /// <summary>
    /// EX06: Delay linija s kontroliranim feedbackom, wet/dry omjerom i opcionalnim low-pass filtrom.
    /// </summary>
    public static StereoPcmBuffer ApplyDelay(
        StereoPcmBuffer source,
        int delayMs,
        double feedback,
        double wetMix,
        double? lowPassHz)
    {
        var frames = source.FrameCount;
        var delaySamples = Math.Clamp((int)Math.Round(delayMs * source.SampleRate / 1000.0), 1, frames - 1);
        var dryMix = (float)(1.0 - wetMix);
        var wet = (float)wetMix;
        var fb = (float)Math.Clamp(feedback, 0.0, 0.85);

        var wetL = new float[frames];
        var wetR = new float[frames];

        var bufL = new float[delaySamples];
        var bufR = new float[delaySamples];
        var idx = 0;

        for (var i = 0; i < frames; i++)
        {
            var delayedL = bufL[idx];
            var delayedR = bufR[idx];

            wetL[i] = delayedL;
            wetR[i] = delayedR;

            bufL[idx] = source.Left[i] + delayedL * fb;
            bufR[idx] = source.Right[i] + delayedR * fb;

            idx++;
            if (idx >= delaySamples)
            {
                idx = 0;
            }
        }

        if (lowPassHz is > 100.0)
        {
            var lp = BiquadCoefficients.FromSpec(
                new EqFilterSpec(EqFilterTypes.LowPass, lowPassHz.Value, 0, 0.7071),
                source.SampleRate);
            lp.ProcessInPlace(wetL);
            lp.ProcessInPlace(wetR);
        }

        var outL = new float[frames];
        var outR = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            outL[i] = source.Left[i] * dryMix + wetL[i] * wet;
            outR[i] = source.Right[i] * dryMix + wetR[i] * wet;
        }

        return new StereoPcmBuffer(outL, outR, source.SampleRate);
    }

    /// <summary>
    /// EX07: Deterministicki stereo-linked feedforward kompresor.
    /// Algoritam je 1:1 identican frontend AudioWorkletProcessoru (compressor-processor.js).
    /// </summary>
    public static StereoPcmBuffer ApplyCompressor(
        StereoPcmBuffer source,
        double ratio,
        int attackMs,
        int releaseMs,
        double thresholdDb,
        double kneeDb,
        double outputGainDb = 0.0)
    {
        var effAttackSec = Math.Max(attackMs, ZeroMsFloorMs) / 1000.0;
        var effReleaseSec = Math.Max(releaseMs, ZeroMsFloorMs) / 1000.0;

        var attackCoeff = Math.Exp(-1.0 / (effAttackSec * source.SampleRate));
        var releaseCoeff = Math.Exp(-1.0 / (effReleaseSec * source.SampleRate));
        var outLinear = (float)DbToLinear(outputGainDb);
        var halfKnee = kneeDb * 0.5;
        var invRatioMinusOne = 1.0 / Math.Max(ratio, 1.0) - 1.0;

        var outL = new float[source.FrameCount];
        var outR = new float[source.FrameCount];

        double envDb = 0.0;

        for (var i = 0; i < source.FrameCount; i++)
        {
            var peak = Math.Max(Math.Abs(source.Left[i]), Math.Abs(source.Right[i]));
            var levelDb = peak > 1e-6f ? 20.0 * Math.Log10(peak) : -120.0;

            double gainReductionDb;
            if (kneeDb > 0.0 && levelDb > thresholdDb - halfKnee && levelDb < thresholdDb + halfKnee)
            {
                var delta = levelDb - thresholdDb + halfKnee;
                gainReductionDb = invRatioMinusOne * (delta * delta) / (2.0 * kneeDb);
            }
            else if (levelDb > thresholdDb)
            {
                gainReductionDb = invRatioMinusOne * (levelDb - thresholdDb);
            }
            else
            {
                gainReductionDb = 0.0;
            }

            // gainReductionDb <= 0 (attenuation in dB). Envelope tracks reduction smoothly.
            var targetGr = gainReductionDb;
            if (targetGr < envDb)
            {
                envDb = attackCoeff * envDb + (1.0 - attackCoeff) * targetGr;
            }
            else
            {
                envDb = releaseCoeff * envDb + (1.0 - releaseCoeff) * targetGr;
            }

            var gain = (float)Math.Pow(10.0, envDb / 20.0) * outLinear;
            outL[i] = source.Left[i] * gain;
            outR[i] = source.Right[i] * gain;
        }

        return new StereoPcmBuffer(outL, outR, source.SampleRate);
    }

    /// <summary>
    /// EX08: Vremenski poravnato miksanje 4 stema s fiksnim headroomom (-12 dB) bez normalizacije.
    /// </summary>
    public static StereoPcmBuffer MixStems(
        IReadOnlyList<(StereoPcmBuffer Buffer, double GainDb)> stems,
        double summingHeadroomDb = RoughMixSummingHeadroomDb)
    {
        if (stems.Count == 0)
        {
            throw new InvalidOperationException("Nema stemova za miksanje.");
        }

        var sampleRate = stems[0].Buffer.SampleRate;
        var frameCount = stems.Min(s => s.Buffer.FrameCount);
        var outL = new float[frameCount];
        var outR = new float[frameCount];
        var master = (float)DbToLinear(summingHeadroomDb);

        foreach (var (buffer, gainDb) in stems)
        {
            if (buffer.SampleRate != sampleRate)
            {
                throw new InvalidOperationException("Stemovi nemaju isti sample rate.");
            }

            var gain = (float)DbToLinear(gainDb) * master;
            for (var i = 0; i < frameCount; i++)
            {
                outL[i] += buffer.Left[i] * gain;
                outR[i] += buffer.Right[i] * gain;
            }
        }

        return new StereoPcmBuffer(outL, outR, sampleRate);
    }

    private static void ScaleInPlace(StereoPcmBuffer buffer, float gain)
    {
        for (var i = 0; i < buffer.FrameCount; i++)
        {
            buffer.Left[i] *= gain;
            buffer.Right[i] *= gain;
        }
    }
}
