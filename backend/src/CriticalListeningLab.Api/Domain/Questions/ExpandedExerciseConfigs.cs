using System.Text.Json.Serialization;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed record EqFrequencySweepConfig(
    string Direction,
    double MinHz,
    double MaxHz,
    double MinGainDb,
    double MaxGainDb,
    double Q,
    double ToleranceOctaves,
    IReadOnlyList<AudioCategory> AllowedCategories);

public sealed record StereoPanConfig(
    int MinPan,
    int MaxPan,
    int TolerancePan,
    IReadOnlyList<AudioCategory> AllowedCategories,
    bool RequireMono = false);

public sealed record GainDifferenceConfig(
    double MinGainDb,
    double MaxGainDb,
    double MinAbsGainDb,
    double ToleranceDb,
    IReadOnlyList<AudioCategory> AllowedCategories);

public sealed record EqMatchConfig(
    IReadOnlyList<string> AllowedFilterTypes,
    int MinActiveFilters,
    int MaxActiveFilters,
    double MinHz,
    double MaxHz,
    double MinGainDb,
    double MaxGainDb,
    double MinQ,
    double MaxQ,
    double ToleranceRmsDb,
    IReadOnlyList<AudioCategory> AllowedCategories);

public sealed record DelayTimeConfig(
    int MinDelayMs,
    int MaxDelayMs,
    int MinSeparationMs,
    int MaxSeparationMs,
    double Feedback,
    double WetMix,
    double? LowPassHz,
    IReadOnlyList<AudioCategory> AllowedCategories);

public sealed record CompressorMatchConfig(
    IReadOnlyList<string> LockedParams,
    IReadOnlyList<double> AllowedRatios,
    IReadOnlyList<int> AllowedAttackMs,
    IReadOnlyList<int> AllowedReleaseMs,
    double FixedRatio,
    int FixedAttackMs,
    int FixedReleaseMs,
    double FixedThresholdDb,
    double FixedKneeDb,
    bool AllowOutputGain,
    IReadOnlyList<AudioCategory> AllowedCategories);

public sealed record RoughMixConfig(
    double MinGainDb,
    double MaxGainDb,
    double? MaxInterStemDiffDb,
    double ToleranceRmsDb,
    int? ClipDurationMs,
    IReadOnlyList<string> AllowedStemGroups);

public static class AdaptiveEqDirections
{
    public const string Boost = "boost";
    public const string Cut = "cut";
    public const string Combined = "combined";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Boost, Cut, Combined
    };
}

public sealed record AdaptiveEqConfig(
    string Direction,
    IReadOnlyList<int> FrequenciesHz,
    IReadOnlyList<double> GainLadderDb,
    double Q);

public static class EqFilterTypes
{
    public const string HighPass = "highpass";
    public const string LowPass = "lowpass";
    public const string Peaking = "peaking";
    public const string HighShelf = "highshelf";
    public const string LowShelf = "lowshelf";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        HighPass, LowPass, Peaking, HighShelf, LowShelf
    };
}

public static class CompressorParamNames
{
    public const string Ratio = "ratio";
    public const string Attack = "attack";
    public const string Release = "release";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Ratio, Attack, Release
    };
}

public static class RoughMixStemRoles
{
    public const string Drums = "drums";
    public const string Guitar = "guitar";
    public const string Bass = "bass";
    public const string Vocal = "vocal";

    public static readonly string[] Ordered = [Drums, Guitar, Bass, Vocal];

    public static string LabelFor(string role) => role switch
    {
        Drums => "Bubnjevi",
        Guitar => "Gitare",
        Bass => "Bas",
        Vocal => "Vokal",
        _ => role
    };
}

// Shared DSP / target / answer DTOs serialized in TargetJson, StudentAnswerJson, EvaluationJson.

public sealed record EqFilterSpec(
    string Type,
    double FrequencyHz,
    double GainDb,
    double Q);

public sealed record EqFrequencySweepTarget(
    Guid AssetId,
    string Direction,
    double FrequencyHz,
    double GainDb,
    double Q);

public sealed record StereoPanTarget(
    Guid AssetId,
    int Pan);

public sealed record GainDifferenceTarget(
    Guid AssetId,
    double GainDb);

public sealed record EqMatchTarget(
    Guid AssetId,
    IReadOnlyList<EqFilterSpec> Filters);

public sealed record DelayTimeTarget(
    Guid AssetId,
    int TargetDelayMs,
    int DistractorDelayMs,
    double Feedback,
    double WetMix,
    double? LowPassHz,
    string CorrectOptionKey);

public sealed record CompressorMatchTarget(
    Guid AssetId,
    double Ratio,
    int AttackMs,
    int ReleaseMs,
    double ThresholdDb,
    double KneeDb);

public sealed record RoughMixStemTarget(
    string Role,
    Guid AssetId,
    double GainDb);

public sealed record RoughMixTarget(
    string StemGroupKey,
    IReadOnlyList<RoughMixStemTarget> Stems);
