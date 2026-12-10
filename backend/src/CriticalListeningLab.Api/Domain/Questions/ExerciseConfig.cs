using System.Text.Json;
using System.Text.Json.Serialization;

namespace CriticalListeningLab.Api.Domain.Questions;

/// <summary>
/// Dopustene vrijednosti za EQ config. Seed test odbija sve izvan ovih skupova.
/// </summary>
public static class ExerciseLimits
{
    public static readonly IReadOnlySet<int> FrequenciesHz =
        new HashSet<int> { 125, 250, 500, 1000, 2000, 4000, 8000 };

    public static readonly IReadOnlySet<int> GainsDb =
        new HashSet<int> { 12, 9, 6, 3, -3, -6, -9, -12 };

    public const double DefaultQ = 1.0;
}

public sealed record EqLevelConfig(
    IReadOnlyList<int> FrequenciesHz,
    IReadOnlyList<int> GainsDb,
    double Q);

public sealed record CompressionOption(
    string Key,
    string Label,
    IReadOnlyList<string> Variants);

public sealed record CompressionLevelConfig(IReadOnlyList<CompressionOption> Options);

public static class ExerciseConfig
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static EqLevelConfig ParseEq(string json)
    {
        var config = JsonSerializer.Deserialize<EqLevelConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("EQ config je prazan.");
        ValidateEq(config);
        return config;
    }

    public static CompressionLevelConfig ParseCompression(string json)
    {
        var config = JsonSerializer.Deserialize<CompressionLevelConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("Compression config je prazan.");
        ValidateCompression(config);
        return config;
    }

    public static EqFrequencySweepConfig ParseEqFrequencySweep(string json)
    {
        var config = JsonSerializer.Deserialize<EqFrequencySweepConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("EqFrequencySweep config je prazan.");
        ValidateEqFrequencySweep(config);
        return config;
    }

    public static StereoPanConfig ParseStereoPan(string json)
    {
        var config = JsonSerializer.Deserialize<StereoPanConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("StereoPan config je prazan.");
        ValidateStereoPan(config);
        return config;
    }

    public static GainDifferenceConfig ParseGainDifference(string json)
    {
        var config = JsonSerializer.Deserialize<GainDifferenceConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("GainDifference config je prazan.");
        ValidateGainDifference(config);
        return config;
    }

    public static EqMatchConfig ParseEqMatch(string json)
    {
        var config = JsonSerializer.Deserialize<EqMatchConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("EqMatch config je prazan.");
        ValidateEqMatch(config);
        return config;
    }

    public static DelayTimeConfig ParseDelayTime(string json)
    {
        var config = JsonSerializer.Deserialize<DelayTimeConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("DelayTime config je prazan.");
        ValidateDelayTime(config);
        return config;
    }

    public static CompressorMatchConfig ParseCompressorMatch(string json)
    {
        var config = JsonSerializer.Deserialize<CompressorMatchConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("CompressorMatch config je prazan.");
        ValidateCompressorMatch(config);
        return config;
    }

    public static RoughMixConfig ParseRoughMix(string json)
    {
        var config = JsonSerializer.Deserialize<RoughMixConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("RoughMix config je prazan.");
        ValidateRoughMix(config);
        return config;
    }

    public static AdaptiveEqConfig ParseAdaptiveEq(string json)
    {
        var config = JsonSerializer.Deserialize<AdaptiveEqConfig>(json, JsonOptions)
                     ?? throw new InvalidOperationException("AdaptiveEq config je prazan.");
        ValidateAdaptiveEq(config);
        return config;
    }

    public static object Parse(ExerciseType type, string json) => type switch
    {
        ExerciseType.EqFrequency or ExerciseType.EqFrequencyAndDirection => ParseEq(json),
        ExerciseType.CompressionChoice => ParseCompression(json),
        ExerciseType.EqBoostFrequency or ExerciseType.EqCutFrequency => ParseEqFrequencySweep(json),
        ExerciseType.StereoPan => ParseStereoPan(json),
        ExerciseType.GainDifference => ParseGainDifference(json),
        ExerciseType.EqMatch => ParseEqMatch(json),
        ExerciseType.DelayTimeChoice => ParseDelayTime(json),
        ExerciseType.CompressionMatch => ParseCompressorMatch(json),
        ExerciseType.RoughMixMemory => ParseRoughMix(json),
        ExerciseType.AdaptiveEq => ParseAdaptiveEq(json),
        _ => throw new InvalidOperationException($"Nepoznat ExerciseType: {type}")
    };

    public static string Serialize<T>(T config) =>
        JsonSerializer.Serialize(config, JsonOptions);

    public static string SerializeEq(EqLevelConfig config) =>
        JsonSerializer.Serialize(config, JsonOptions);

    public static string SerializeCompression(CompressionLevelConfig config) =>
        JsonSerializer.Serialize(config, JsonOptions);

    public static void ValidateEq(EqLevelConfig config)
    {
        if (config.FrequenciesHz is not { Count: > 0 })
        {
            throw new InvalidOperationException("EQ config mora imati barem jednu frekvenciju.");
        }

        if (config.GainsDb is not { Count: > 0 })
        {
            throw new InvalidOperationException("EQ config mora imati barem jedan gain.");
        }

        if (config.FrequenciesHz.Any(f => !ExerciseLimits.FrequenciesHz.Contains(f)))
        {
            throw new InvalidOperationException(
                $"EQ config sadrzi nedopustenu frekvenciju: {string.Join(",", config.FrequenciesHz)}");
        }

        if (config.GainsDb.Any(g => !ExerciseLimits.GainsDb.Contains(g)))
        {
            throw new InvalidOperationException(
                $"EQ config sadrzi nedopusten gain: {string.Join(",", config.GainsDb)}");
        }

        if (config.Q <= 0)
        {
            throw new InvalidOperationException("EQ Q mora biti veci od nule.");
        }
    }

    public static void ValidateCompression(CompressionLevelConfig config)
    {
        if (config.Options is not { Count: > 0 })
        {
            throw new InvalidOperationException("Compression config mora imati barem jednu opciju.");
        }

        foreach (var option in config.Options)
        {
            if (string.IsNullOrWhiteSpace(option.Key) || string.IsNullOrWhiteSpace(option.Label))
            {
                throw new InvalidOperationException("Compression opcija mora imati key i label.");
            }

            if (option.Variants is not { Count: > 0 })
            {
                throw new InvalidOperationException(
                    $"Compression opcija '{option.Key}' mora imati barem jednu varijantu.");
            }
        }
    }

    public static void ValidateEqFrequencySweep(EqFrequencySweepConfig config)
    {
        if (config.Direction is not ("boost" or "cut"))
        {
            throw new InvalidOperationException("Direction mora biti 'boost' ili 'cut'.");
        }

        if (config.MinHz < 20 || config.MaxHz > 20000 || config.MinHz >= config.MaxHz)
        {
            throw new InvalidOperationException("Raspon frekvencija mora biti unutar 20 Hz - 20 kHz.");
        }

        if (config.MinGainDb <= 0 || config.MaxGainDb < config.MinGainDb || config.MaxGainDb > 18)
        {
            throw new InvalidOperationException("Raspon gaina mora biti > 0 i <= 18 dB.");
        }

        if (config.Q <= 0)
        {
            throw new InvalidOperationException("Q mora biti veci od nule.");
        }

        if (config.ToleranceOctaves <= 0 || config.ToleranceOctaves > 2.0)
        {
            throw new InvalidOperationException("Tolerancija u oktavama mora biti u rasponu (0, 2].");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateStereoPan(StereoPanConfig config)
    {
        if (config.MinPan < -100 || config.MaxPan > 100 || config.MinPan >= config.MaxPan)
        {
            throw new InvalidOperationException("Pan raspon mora biti unutar [-100, +100].");
        }

        if (config.TolerancePan <= 0 || config.TolerancePan > 100)
        {
            throw new InvalidOperationException("Pan tolerancija mora biti u rasponu (0, 100].");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateGainDifference(GainDifferenceConfig config)
    {
        if (config.MinGainDb < -12 || config.MaxGainDb > 12 || config.MinGainDb >= config.MaxGainDb)
        {
            throw new InvalidOperationException("Gain raspon mora biti unutar [-12, +12] dB.");
        }

        if (config.MinAbsGainDb < 0 || config.MinAbsGainDb > Math.Max(Math.Abs(config.MinGainDb), Math.Abs(config.MaxGainDb)))
        {
            throw new InvalidOperationException("MinAbsGainDb nije valjan za zadani raspon.");
        }

        if (config.ToleranceDb <= 0 || config.ToleranceDb > 12)
        {
            throw new InvalidOperationException("Gain tolerancija mora biti u rasponu (0, 12] dB.");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateEqMatch(EqMatchConfig config)
    {
        if (config.AllowedFilterTypes is not { Count: > 0 }
            || config.AllowedFilterTypes.Any(t => !EqFilterTypes.All.Contains(t)))
        {
            throw new InvalidOperationException("EqMatch sadrzi nepodrzan tip filtra.");
        }

        if (config.MinActiveFilters < 1 || config.MaxActiveFilters < config.MinActiveFilters || config.MaxActiveFilters > 5)
        {
            throw new InvalidOperationException("Broj aktivnih filtara mora biti izmedu 1 i 5.");
        }

        if (config.MinHz < 20 || config.MaxHz > 20000 || config.MinHz >= config.MaxHz)
        {
            throw new InvalidOperationException("EqMatch frekvencijski raspon nije valjan.");
        }

        if (config.MinGainDb >= config.MaxGainDb || config.MinGainDb < -18 || config.MaxGainDb > 18)
        {
            throw new InvalidOperationException("EqMatch raspon gaina nije valjan.");
        }

        if (config.MinQ <= 0 || config.MaxQ < config.MinQ)
        {
            throw new InvalidOperationException("EqMatch Q raspon nije valjan.");
        }

        if (config.ToleranceRmsDb <= 0 || config.ToleranceRmsDb > 12)
        {
            throw new InvalidOperationException("EqMatch RMS tolerancija mora biti u rasponu (0, 12] dB.");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateDelayTime(DelayTimeConfig config)
    {
        if (config.MinDelayMs < 10 || config.MaxDelayMs > 1500 || config.MinDelayMs >= config.MaxDelayMs)
        {
            throw new InvalidOperationException("Delay raspon mora biti unutar [10, 1500] ms.");
        }

        if (config.MinSeparationMs <= 0 || config.MaxSeparationMs < config.MinSeparationMs)
        {
            throw new InvalidOperationException("Raspon razlike delay opcija nije valjan.");
        }

        if (config.Feedback < 0 || config.Feedback >= 0.9)
        {
            throw new InvalidOperationException("Delay feedback mora biti u [0, 0.9).");
        }

        if (config.WetMix <= 0 || config.WetMix > 1.0)
        {
            throw new InvalidOperationException("Delay wetMix mora biti u (0, 1].");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateCompressorMatch(CompressorMatchConfig config)
    {
        if (config.LockedParams.Any(p => !CompressorParamNames.All.Contains(p)))
        {
            throw new InvalidOperationException("CompressorMatch sadrzi nepoznat zakljucani parametar.");
        }

        if (config.AllowedRatios is not { Count: > 0 } || config.AllowedRatios.Any(r => r < 1))
        {
            throw new InvalidOperationException("AllowedRatios mora imati barem jednu vrijednost >= 1.");
        }

        if (config.AllowedAttackMs is not { Count: > 0 } || config.AllowedAttackMs.Any(a => a < 0))
        {
            throw new InvalidOperationException("AllowedAttackMs mora imati nenegativne vrijednosti.");
        }

        if (config.AllowedReleaseMs is not { Count: > 0 } || config.AllowedReleaseMs.Any(r => r < 0))
        {
            throw new InvalidOperationException("AllowedReleaseMs mora imati nenegativne vrijednosti.");
        }

        if (config.AllowedCategories is not { Count: > 0 })
        {
            throw new InvalidOperationException("Mora biti dopustena barem jedna kategorija izvora.");
        }
    }

    public static void ValidateRoughMix(RoughMixConfig config)
    {
        if (config.MinGainDb < -24 || config.MaxGainDb > 12 || config.MinGainDb >= config.MaxGainDb)
        {
            throw new InvalidOperationException("RoughMix gain raspon mora biti unutar [-24, +12] dB.");
        }

        if (config.ToleranceRmsDb <= 0 || config.ToleranceRmsDb > 12)
        {
            throw new InvalidOperationException("RoughMix RMS tolerancija mora biti u rasponu (0, 12] dB.");
        }

        if (config.AllowedStemGroups is not { Count: > 0 })
        {
            throw new InvalidOperationException("RoughMix mora imati barem jednu grupu stemova.");
        }
    }

    public static void ValidateAdaptiveEq(AdaptiveEqConfig config)
    {
        if (!AdaptiveEqDirections.All.Contains(config.Direction))
        {
            throw new InvalidOperationException("AdaptiveEq smjer mora biti 'boost', 'cut' ili 'combined'.");
        }

        if (config.FrequenciesHz is not { Count: > 0 }
            || config.FrequenciesHz.Any(f => !ExerciseLimits.FrequenciesHz.Contains(f)))
        {
            throw new InvalidOperationException("AdaptiveEq sadrzi nedopustene frekvencije.");
        }

        if (config.GainLadderDb is not { Count: >= 2 })
        {
            throw new InvalidOperationException("AdaptiveEq mora imati barem 2 razine gaina.");
        }

        for (var i = 0; i < config.GainLadderDb.Count; i++)
        {
            var g = config.GainLadderDb[i];
            if (g <= 0 || g > 18)
            {
                throw new InvalidOperationException("AdaptiveEq gain mora biti u rasponu (0, 18] dB.");
            }

            if (i > 0 && g >= config.GainLadderDb[i - 1])
            {
                throw new InvalidOperationException("AdaptiveEq ljestvica gaina mora biti strogo padajuca.");
            }
        }

        if (config.Q <= 0)
        {
            throw new InvalidOperationException("AdaptiveEq Q mora biti veci od nule.");
        }
    }
}
