using CriticalListeningLab.Api.Data.Seed;

namespace CriticalListeningLab.Api.Features.Modules;

/// <summary>
/// Centralna definicija pravila vođene progresije između modula i
/// povezanosti dostupnosti nastavnika (npr. Parametri kompresora prate Kompresiju).
/// </summary>
public static class ModuleProgressionRules
{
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
    private static readonly Guid GainDiffL2Id = SeedIds.Level("gain-difference", "gain", 2);

    private static readonly Guid EqMatchSourceId = SeedIds.Source("eq-match", CatalogSeeder.MixedSourceSlug);
    private static readonly Guid EqMatchL1Id = SeedIds.Level("eq-match", "match", 1);

    private static readonly Guid CompressionL2Id = SeedIds.Level("compression", "detection", 2);

    /// <summary>
    /// Vraća slug nadređenog modula čiju nastavničku dostupnost ovaj modul prati.
    /// <c>compression-match</c> prati ručnu kontrolu modula <c>compression</c>.
    /// </summary>
    public static string? GetTeacherLinkedModuleSlug(string moduleSlug) =>
        moduleSlug == "compression-match" ? "compression" : null;

    /// <summary>
    /// Evaluira studentske preduvjete za zadani modul na temelju položenih parova (AudioSourceId, ExerciseLevelId).
    /// Moduli bez preduvjeta (<c>eq</c>, <c>compression</c>) vraćaju praznu listu.
    /// </summary>
    public static IReadOnlyList<ModulePrerequisiteStatus> EvaluatePrerequisites(
        string moduleSlug,
        IReadOnlySet<(Guid AudioSourceId, Guid ExerciseLevelId)> passed)
    {
        return moduleSlug switch
        {
            // Faza 0 i ručno kontrolirani modul kompresije nemaju studentske preduvjete.
            "eq" or "compression" => [],

            // Faza 1: Osnovna ekvalizacija na ružičastom šumu (Boost +12 dB svih 7 frekvencija i Boost +9 dB).
            "gain-difference" or "stereo-pan" or "adaptive-eq" =>
            [
                new("Osnovna ekvalizacija: Boost +12 dB (Ružičasti šum)", passed.Contains((PinkNoiseSourceId, EqBoostL2Id))),
                new("Osnovna ekvalizacija: Boost +9 dB (Ružičasti šum)", passed.Contains((PinkNoiseSourceId, EqBoostL3Id)))
            ],

            // Faza 2: Prepoznavanje točne frekvencije i Vrijeme kašnjenja.
            "eq-frequency" =>
            [
                new("Osnovna ekvalizacija: Cut -12 dB", passed.Any(p => p.ExerciseLevelId == EqCutL1Id)),
                new(
                    "Osnovna ekvalizacija: barem 1 razina na glazbenom izvoru",
                    passed.Any(p => MusicalEqSourceIds.Contains(p.AudioSourceId)
                                    && !EqIntroLevelIds.Contains(p.ExerciseLevelId)))
            ],

            "delay-time" =>
            [
                new("Stereo panorama: Nivo 1 (Tolerancija ±25)", passed.Contains((StereoPanSourceId, StereoPanL1Id)))
            ],

            // Faza 3: Usklađivanje EQ krivulje.
            "eq-match" =>
            [
                new("Prepoznavanje točne frekvencije: Boost · ±0.70 okt.", passed.Contains((EqFrequencySourceId, EqFrequencyBoostL2Id))),
                new("Prepoznavanje točne frekvencije: Cut · ±1.00 okt.", passed.Contains((EqFrequencySourceId, EqFrequencyCutL1Id))),
                new("Promjena glasnoće: Tolerancija ±2.5 dB", passed.Contains((GainDiffSourceId, GainDiffL1Id)))
            ],

            // Parametri kompresora: nakon što nastavnik uključi Kompresiju, student polaže Nivo 2 Kompresije.
            "compression-match" =>
            [
                new(
                    "Kompresija: Nivo 2 („Koliko je signal kompresiran?”)",
                    passed.Any(p => p.ExerciseLevelId == CompressionL2Id))
            ],

            // Faza 4 (završni modul): Grubi miks.
            "rough-mix" =>
            [
                new("Promjena glasnoće: Tolerancija ±1.5 dB", passed.Contains((GainDiffSourceId, GainDiffL2Id))),
                new("Usklađivanje EQ krivulje: HPF ili LPF filtar", passed.Contains((EqMatchSourceId, EqMatchL1Id)))
            ],

            _ => []
        };
    }
}
