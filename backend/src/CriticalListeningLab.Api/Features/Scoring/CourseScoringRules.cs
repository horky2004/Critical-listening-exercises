using CriticalListeningLab.Api.Data.Seed;

namespace CriticalListeningLab.Api.Features.Scoring;

/// <summary>
/// Centralna pravila bodovanja kolegija (Model 1 + 1 bod za Promjenjivu ekvalizaciju = 10 bodova).
/// </summary>
public static class CourseScoringRules
{
    public const double MaxPoints = 10.0;

    private static readonly Guid PinkNoiseSourceId = SeedIds.Source("eq", CatalogSeeder.StarterEqSourceSlug);
    private static readonly Guid EqBoostL2Id = SeedIds.Level("eq", "boost", 2);
    private static readonly Guid EqBoostL3Id = SeedIds.Level("eq", "boost", 3);
    private static readonly Guid EqCutL1Id = SeedIds.Level("eq", "cut", 1);

    private static readonly HashSet<Guid> MusicalEqSourceIds = CatalogSeeder.MusicalEqSourceSlugs
        .Select(slug => SeedIds.Source("eq", slug))
        .ToHashSet();

    private static readonly HashSet<Guid> EqIntroLevelIds =
    [
        SeedIds.Level("eq", CatalogSeeder.IntroSegmentKey, 1),
        SeedIds.Level("eq", CatalogSeeder.IntroSegmentKey, 2),
        SeedIds.Level("eq", CatalogSeeder.IntroSegmentKey, 3)
    ];

    private static readonly Guid StereoPanSourceId = SeedIds.Source("stereo-pan", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid StereoPanL1Id = SeedIds.Level("stereo-pan", "pan", 1);

    private static readonly Guid EqFrequencySourceId = SeedIds.Source("eq-frequency", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid EqFrequencyBoostL2Id = SeedIds.Level("eq-frequency", "boost", 2);
    private static readonly Guid EqFrequencyCutL1Id = SeedIds.Level("eq-frequency", "cut", 1);

    private static readonly Guid GainDiffSourceId = SeedIds.Source("gain-difference", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid GainDiffL1Id = SeedIds.Level("gain-difference", "gain", 1);

    private static readonly Guid DelayTimeSourceId = SeedIds.Source("delay-time", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid DelayTimeL1Id = SeedIds.Level("delay-time", "delay", 1);

    private static readonly Guid CompressionL1Id = SeedIds.Level("compression", "detection", 1);
    private static readonly Guid CompressionL2Id = SeedIds.Level("compression", "detection", 2);

    private static readonly Guid CompressionMatchSourceId =
        SeedIds.Source("compression-match", CatalogSeeder.MixedSourceSlug);

    private static readonly Guid RoughMixSourceId = SeedIds.Source("rough-mix", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid RoughMixL1Id = SeedIds.Level("rough-mix", "mix", 1);

    public static CourseScoreSummary Evaluate(
        IReadOnlySet<(Guid AudioSourceId, Guid ExerciseLevelId)> passed,
        int completedAdaptiveEqSessions)
    {
        var hasBoostL2 = passed.Contains((PinkNoiseSourceId, EqBoostL2Id));
        var hasBoostL3 = passed.Contains((PinkNoiseSourceId, EqBoostL3Id));

        var hasCutL1 = passed.Any(p => p.ExerciseLevelId == EqCutL1Id);
        var hasMusicalEq = passed.Any(p =>
            MusicalEqSourceIds.Contains(p.AudioSourceId) && !EqIntroLevelIds.Contains(p.ExerciseLevelId));
        var eqCutAndMusicMet = (hasCutL1 ? 1 : 0) + (hasMusicalEq ? 1 : 0);

        var hasStereoPanL1 = passed.Contains((StereoPanSourceId, StereoPanL1Id));

        var hasEqFreqBoostL2 = passed.Contains((EqFrequencySourceId, EqFrequencyBoostL2Id));
        var hasEqFreqCutL1 = passed.Contains((EqFrequencySourceId, EqFrequencyCutL1Id));
        var hasGainL1 = passed.Contains((GainDiffSourceId, GainDiffL1Id));
        var activeEqAndGainMet = (hasEqFreqBoostL2 ? 1 : 0) + (hasEqFreqCutL1 ? 1 : 0) + (hasGainL1 ? 1 : 0);

        var hasDelayL1 = passed.Contains((DelayTimeSourceId, DelayTimeL1Id));

        var hasCompL1 = passed.Any(p => p.ExerciseLevelId == CompressionL1Id);
        var hasCompL2 = passed.Any(p => p.ExerciseLevelId == CompressionL2Id);
        var compCoreMet = (hasCompL1 ? 1 : 0) + (hasCompL2 ? 1 : 0);

        var hasCompMatchAny = passed.Any(p => p.AudioSourceId == CompressionMatchSourceId);
        var hasRoughMixL1 = passed.Contains((RoughMixSourceId, RoughMixL1Id));

        var adaptiveCapped = Math.Clamp(completedAdaptiveEqSessions, 0, 2);
        var adaptivePoints = adaptiveCapped * 0.5;

        var criteria = new List<CourseScoreCriterion>
        {
            new(
                "eq-boost-12",
                "1. Osnove ekvalizacije",
                "Osnovna ekvalizacija: Boost +12 dB (Ružičasti šum)",
                "Položen uvod i Boost +12 dB (svih 7 frekvencija) na ružičastom šumu.",
                hasBoostL2 ? 1.0 : 0.0,
                1.0,
                hasBoostL2),
            new(
                "eq-boost-9",
                "1. Osnove ekvalizacije",
                "Osnovna ekvalizacija: Boost +9 dB (Ružičasti šum)",
                "Položen Boost +9 dB na ružičastom šumu (otključava Fazu 1).",
                hasBoostL3 ? 1.0 : 0.0,
                1.0,
                hasBoostL3),
            new(
                "eq-cut-and-music",
                "2. Širina osnovnih vještina",
                "Osnovna ekvalizacija: Cut -12 dB i glazbeni izvor",
                "Položen Cut -12 dB i barem 1 klasična razina na glazbenom EQ izvoru.",
                eqCutAndMusicMet == 2 ? 1.0 : 0.0,
                1.0,
                eqCutAndMusicMet == 2,
                eqCutAndMusicMet is 1 ? "1 / 2 uvjeta" : null),
            new(
                "stereo-pan-l1",
                "2. Širina osnovnih vještina",
                "Stereo panorama: Nivo 1",
                "Položen Nivo 1 (Tolerancija ±25) u modulu Stereo panorama.",
                hasStereoPanL1 ? 1.0 : 0.0,
                1.0,
                hasStereoPanL1),
            new(
                "active-eq-and-gain",
                "3. Aktivni EQ, glasnoća i kašnjenje",
                "Prepoznavanje točne frekvencije i Promjena glasnoće",
                "Položeni Prepoznavanje točne frekvencije (Boost ±0.70 okt. i Cut ±1.00 okt.) te Promjena glasnoće L1 (±2.5 dB).",
                activeEqAndGainMet == 3 ? 1.0 : 0.0,
                1.0,
                activeEqAndGainMet == 3,
                activeEqAndGainMet is > 0 and < 3 ? $"{activeEqAndGainMet} / 3 uvjeta" : null),
            new(
                "delay-time-l1",
                "3. Aktivni EQ, glasnoća i kašnjenje",
                "Vrijeme kašnjenja: Nivo 1",
                "Položen Nivo 1 (120–250 ms) u modulu Vrijeme kašnjenja.",
                hasDelayL1 ? 1.0 : 0.0,
                1.0,
                hasDelayL1),
            new(
                "compression-core",
                "4. Kompresija",
                "Kompresija: Nivo 1 i Nivo 2",
                "Položeni Nivo 1 i Nivo 2 u modulu Kompresija na bilo kojem izvoru.",
                compCoreMet == 2 ? 1.0 : 0.0,
                1.0,
                compCoreMet == 2,
                compCoreMet == 1 ? "1 / 2 uvjeta" : null),
            new(
                "compression-match-l1",
                "4. Kompresija",
                "Parametri kompresora: barem 1 razina",
                "Položena barem 1 razina u modulu Parametri kompresora.",
                hasCompMatchAny ? 1.0 : 0.0,
                1.0,
                hasCompMatchAny),
            new(
                "rough-mix-l1",
                "5. Završna sinteza",
                "Grubi miks: Nivo 1",
                "Položen Grubi miks Nivo 1 (podrazumijeva položene Promjena glasnoće L2 i Usklađivanje EQ krivulje L1).",
                hasRoughMixL1 ? 1.0 : 0.0,
                1.0,
                hasRoughMixL1),
            new(
                "adaptive-eq",
                "6. Dijagnostika uha",
                "Promjenjiva ekvalizacija (2 sesije)",
                "0,5 boda po završenoj sesiji u Promjenjivoj ekvalizaciji (maks. 2 sesije, neovisno o pragu u dB).",
                adaptivePoints,
                1.0,
                adaptiveCapped >= 2,
                adaptiveCapped < 2 ? $"{adaptiveCapped} / 2 sesije" : null)
        };

        var earned = Math.Round(criteria.Sum(c => c.EarnedPoints), 2);
        return new CourseScoreSummary(earned, MaxPoints, criteria);
    }
}
