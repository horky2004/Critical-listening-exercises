using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Questions;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Data.Seed;

public static class CatalogSeeder
{
    public const string CohortName = "2025/26";
    public const string IntroSegmentKey = "intro";
    public const string StarterEqSourceSlug = "pink-noise";
    public const string MixedSourceSlug = "mixed";
    public static readonly string[] MusicalEqSourceSlugs = ["drums", "acoustic-guitar", "vocal"];
    public const int QuestionCount = 20;
    public const int PassThreshold = 16;
    public const int IntroQuestionCount = 6;
    public const int IntroPassThreshold = 0;
    public const int CompressionDetection1QuestionCount = 10;
    public const int CompressionDetection1PassThreshold = 8;

    public const int EqSweepQuestionCount = 10;
    public const int EqSweepPassThreshold = 7;
    public const int StereoPanQuestionCount = 10;
    public const int StereoPanPassThreshold = 7;
    public const int DelayQuestionCount = 10;
    public const int DelayPassThreshold = 8;
    public const int SixQuestionCount = 6;
    public const int SixPassThreshold = 4;
    public const int AdaptiveEqQuestionCount = 40;
    public const int AdaptiveEqPassThreshold = 20;

    public static readonly string[] CompressionVariantOrder =
        ["uncompressed", "light", "heavy", "ratio-2", "ratio-4", "ratio-12"];

    public static readonly string[] ExpandedModuleSlugs =
    [
        "eq-frequency",
        "stereo-pan",
        "gain-difference",
        "eq-match",
        "delay-time",
        "compression-match",
        "rough-mix",
        "adaptive-eq"
    ];

    public const int CompressionDrumsDurationMs = 9822;
    public const int CompressionVocalDurationMs = 15882;

    private static readonly int[] All7 = [125, 250, 500, 1000, 2000, 4000, 8000];
    private static readonly int[] BoostL1Freq = [125, 500, 2000, 8000];

    private static readonly AudioCategory[] AllMainCategories =
    [
        AudioCategory.FullMix,
        AudioCategory.Drums,
        AudioCategory.AcousticGuitar,
        AudioCategory.Vocal
    ];

    public static async Task EnsureAsync(AppDbContext db, CancellationToken ct = default)
    {
        var cohortId = SeedIds.Cohort(CohortName);
        if (db.Cohorts.Find(cohortId) is null)
        {
            db.Cohorts.Add(new Cohort
            {
                Id = cohortId,
                Name = CohortName,
                IsActive = true,
                GuidedProgressionEnabled = true,
                CreatedAt = DateTimeOffset.UnixEpoch
            });
        }

        UpsertModule(db, "eq", "Osnovna ekvalizacija", "Vježbe prepoznavanja frekvencijskih promjena", 1);
        UpsertModule(db, "compression", "Kompresija", "Vježbe prepoznavanja dinamičke obrade", 8);

        SeedEq(db);
        SeedCompression(db);
        SeedExpandedModules(db);

        await db.SaveChangesAsync(ct);
        await BackfillIntroForExistingPassesAsync(db, ct);
    }

    /// <summary>
    /// Studenti koji su vec polozili BOOST L1/L2 prije uvoda ne smiju ostati zakljucani.
    /// </summary>
    private static async Task BackfillIntroForExistingPassesAsync(AppDbContext db, CancellationToken ct)
    {
        var intro1 = SeedIds.Level("eq", IntroSegmentKey, 1);
        var intro2 = SeedIds.Level("eq", IntroSegmentKey, 2);
        var intro3 = SeedIds.Level("eq", IntroSegmentKey, 3);
        var boost1 = SeedIds.Level("eq", "boost", 1);
        var boost2 = SeedIds.Level("eq", "boost", 2);

        var passed = await db.StudentProgress.AsNoTracking()
            .Where(p => p.IsPassed && (p.ExerciseLevelId == boost1 || p.ExerciseLevelId == boost2))
            .ToListAsync(ct);
        if (passed.Count == 0)
        {
            return;
        }

        var existing = (await db.StudentProgress.AsNoTracking()
                .Where(p => p.ExerciseLevelId == intro1 || p.ExerciseLevelId == intro2 || p.ExerciseLevelId == intro3)
                .Select(p => new { p.UserId, p.AudioSourceId, p.ExerciseLevelId })
                .ToListAsync(ct))
            .Select(p => (p.UserId, p.AudioSourceId, p.ExerciseLevelId))
            .ToHashSet();

        var now = DateTimeOffset.UtcNow;
        foreach (var row in passed)
        {
            Ensure(intro1, row);
            Ensure(intro2, row);
            if (row.ExerciseLevelId == boost2)
            {
                Ensure(intro3, row);
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
        }

        void Ensure(Guid levelId, StudentProgress row)
        {
            if (!existing.Add((row.UserId, row.AudioSourceId, levelId)))
            {
                return;
            }

            db.StudentProgress.Add(new StudentProgress
            {
                Id = Guid.CreateVersion7(),
                UserId = row.UserId,
                AudioSourceId = row.AudioSourceId,
                ExerciseLevelId = levelId,
                BestScore = 0,
                IsPassed = true,
                AttemptCount = 1,
                FirstPassedAt = now,
                LastAttemptAt = now
            });
        }
    }

    private static void SeedEq(AppDbContext db)
    {
        SeedSource(db, "eq", "pink-noise", "Ružičasti šum", 1);
        SeedSource(db, "eq", "drums", "Bubnjevi", 2);
        SeedSource(db, "eq", "acoustic-guitar", "Akustična gitara", 3);
        SeedSource(db, "eq", "vocal", "Vokal", 4);

        SeedAsset(db, "eq", "pink-noise", "full", "eq/pink-noise.flac", "audio/flac", 9746);
        SeedAsset(db, "eq", "drums", "full", "eq/drums.flac", "audio/flac", 9771);
        SeedAsset(db, "eq", "acoustic-guitar", "full", "eq/acoustic-guitar.flac", "audio/flac", 19492);
        SeedAsset(db, "eq", "vocal", "full", "eq/vocal.flac", "audio/flac", 15838);

        var intro = SeedSegment(db, "eq", IntroSegmentKey, "Upoznavanje", 0);
        var boost = SeedSegment(db, "eq", "boost", "Boost", 1);
        var cut = SeedSegment(db, "eq", "cut", "Cut", 2);
        var combined = SeedSegment(db, "eq", "combined", "Kombinirano", 3);

        SeedEqLevel(db, "eq", intro, 1, "125 Hz ili 500 Hz", ExerciseType.EqFrequency, [125, 500], [12],
            IntroQuestionCount, IntroPassThreshold);
        SeedEqLevel(db, "eq", intro, 2, "2 kHz ili 8 kHz", ExerciseType.EqFrequency, [2000, 8000], [12],
            IntroQuestionCount, IntroPassThreshold);
        SeedEqLevel(db, "eq", intro, 3, "250 Hz, 1 kHz ili 4 kHz", ExerciseType.EqFrequency, [250, 1000, 4000], [12],
            IntroQuestionCount, IntroPassThreshold);

        SeedEqLevel(db, "eq", boost, 1, "Boost +12 dB", ExerciseType.EqFrequency, BoostL1Freq, [12]);
        SeedEqLevel(db, "eq", boost, 2, "Boost +12 dB", ExerciseType.EqFrequency, All7, [12]);
        SeedEqLevel(db, "eq", boost, 3, "Boost +9 dB", ExerciseType.EqFrequency, All7, [9]);
        SeedEqLevel(db, "eq", boost, 4, "Boost +6 dB", ExerciseType.EqFrequency, All7, [6]);
        SeedEqLevel(db, "eq", boost, 5, "Boost +3 dB", ExerciseType.EqFrequency, All7, [3]);

        SeedEqLevel(db, "eq", cut, 1, "Cut -12 dB", ExerciseType.EqFrequency, All7, [-12]);
        SeedEqLevel(db, "eq", cut, 2, "Cut -9 dB", ExerciseType.EqFrequency, All7, [-9]);
        SeedEqLevel(db, "eq", cut, 3, "Cut -6 dB", ExerciseType.EqFrequency, All7, [-6]);
        SeedEqLevel(db, "eq", cut, 4, "Cut -3 dB", ExerciseType.EqFrequency, All7, [-3]);

        SeedEqLevel(db, "eq", combined, 1, "Kombinirano +/-12 dB", ExerciseType.EqFrequencyAndDirection, All7, [12, -12]);
        SeedEqLevel(db, "eq", combined, 2, "Kombinirano +/-9 dB", ExerciseType.EqFrequencyAndDirection, All7, [9, -9]);
        SeedEqLevel(db, "eq", combined, 3, "Kombinirano +/-6 dB", ExerciseType.EqFrequencyAndDirection, All7, [6, -6]);
        SeedEqLevel(db, "eq", combined, 4, "Kombinirano +/-3 dB", ExerciseType.EqFrequencyAndDirection, All7, [3, -3]);

        Require(db, "eq", IntroSegmentKey, 2, "eq", IntroSegmentKey, 1);
        Require(db, "eq", "boost", 1, "eq", IntroSegmentKey, 2);
        Require(db, "eq", IntroSegmentKey, 3, "eq", "boost", 1);
        Require(db, "eq", "boost", 2, "eq", IntroSegmentKey, 3);
        Require(db, "eq", "boost", 3, "eq", "boost", 2);
        Require(db, "eq", "boost", 4, "eq", "boost", 3);
        Require(db, "eq", "boost", 5, "eq", "boost", 4);
        Require(db, "eq", "cut", 1, "eq", "boost", 3);
        Require(db, "eq", "cut", 2, "eq", "cut", 1);
        Require(db, "eq", "cut", 3, "eq", "cut", 2);
        Require(db, "eq", "cut", 4, "eq", "cut", 3);
        Require(db, "eq", "combined", 1, "eq", "cut", 3);
        Require(db, "eq", "combined", 2, "eq", "combined", 1);
        Require(db, "eq", "combined", 3, "eq", "combined", 2);
        Require(db, "eq", "combined", 4, "eq", "combined", 3);
    }

    private static void SeedCompression(AppDbContext db)
    {
        SeedSource(db, "compression", "drums", "Bubnjevi", 1);
        SeedSource(db, "compression", "vocal", "Vokal", 2);

        foreach (var source in new[] { "drums", "vocal" })
        {
            var durationMs = source == "drums" ? CompressionDrumsDurationMs : CompressionVocalDurationMs;
            foreach (var variant in CompressionVariantOrder)
            {
                SeedAsset(db, "compression", source, variant,
                    $"compression/{source}/{variant}.mp3", "audio/mpeg", durationMs);
            }
        }

        var detection = SeedSegment(db, "compression", "detection", "Prepoznavanje kompresije", 1);

        SeedCompressionLevel(db, detection, 1, "Je li signal kompresiran?",
            new CompressionLevelConfig(
            [
                new("uncompressed", "Nije kompresiran", ["uncompressed"]),
                new("compressed", "Kompresiran", ["heavy"])
            ]),
            CompressionDetection1QuestionCount,
            CompressionDetection1PassThreshold);

        SeedCompressionLevel(db, detection, 2, "Koliko je signal kompresiran?",
            new CompressionLevelConfig(
            [
                new("uncompressed", "Nije kompresiran", ["uncompressed"]),
                new("light", "Lagano kompresiran", ["light"]),
                new("heavy", "Jako kompresiran", ["heavy"])
            ]));

        SeedCompressionLevel(db, detection, 3, "Koji je omjer kompresije?",
            new CompressionLevelConfig(
            [
                new("ratio-2", "2:1", ["ratio-2"]),
                new("ratio-4", "4:1", ["ratio-4"]),
                new("ratio-12", "12:1", ["ratio-12"])
            ]));

        Require(db, "compression", "detection", 2, "compression", "detection", 1);
        Require(db, "compression", "detection", 3, "compression", "detection", 2);
    }

    private static void SeedExpandedModules(AppDbContext db)
    {
        // EX01 & EX02: EQ Boost / Cut Frequency
        UpsertModule(db, "eq-frequency", "Prepoznavanje točne frekvencije",
            "Prepoznavanje ciljne frekvencije boost ili cut filtra na logaritamskoj skali", 5);
        SeedSource(db, "eq-frequency", MixedSourceSlug, "Nasumični izvori", 1);

        // Zajednicki WAV audio bazen za prosirene vjezbe (dekodira se nativno u C# bez vanjskih ovisnosti)
        SeedPoolAsset(db, "eq-frequency", MixedSourceSlug, "pool-full-mix", "pool/full-mix.wav", 9746,
            AudioCategory.FullMix, channelCount: 2);
        SeedPoolAsset(db, "eq-frequency", MixedSourceSlug, "pool-drums", "pool/drums.wav", 9746,
            AudioCategory.Drums, channelCount: 2);
        SeedPoolAsset(db, "eq-frequency", MixedSourceSlug, "pool-acoustic-guitar", "pool/acoustic-guitar.wav", 9746,
            AudioCategory.AcousticGuitar, channelCount: 2);
        SeedPoolAsset(db, "eq-frequency", MixedSourceSlug, "pool-vocal", "pool/vocal.wav", 9746,
            AudioCategory.Vocal, channelCount: 1);

        var eqBoostSeg = SeedSegment(db, "eq-frequency", "boost", "EQ Boost", 1);
        var eqCutSeg = SeedSegment(db, "eq-frequency", "cut", "EQ Cut", 2);

        SeedExpandedLevel(db, "eq-frequency", eqBoostSeg, 1, "Boost · ±1.00 okt.",
            ExerciseType.EqBoostFrequency,
            new EqFrequencySweepConfig("boost", 80, 12000, 9.0, 12.0, 1.4, 1.00, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqBoostSeg, 2, "Boost · ±0.70 okt.",
            ExerciseType.EqBoostFrequency,
            new EqFrequencySweepConfig("boost", 60, 14000, 6.0, 9.0, 1.8, 0.70, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqBoostSeg, 3, "Boost · ±0.50 okt.",
            ExerciseType.EqBoostFrequency,
            new EqFrequencySweepConfig("boost", 50, 15000, 4.0, 7.0, 2.2, 0.50, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqBoostSeg, 4, "Boost · ±0.36 okt.",
            ExerciseType.EqBoostFrequency,
            new EqFrequencySweepConfig("boost", 40, 16000, 3.0, 5.0, 2.8, 0.36, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);

        SeedExpandedLevel(db, "eq-frequency", eqCutSeg, 1, "Cut · ±1.00 okt.",
            ExerciseType.EqCutFrequency,
            new EqFrequencySweepConfig("cut", 80, 12000, 9.0, 12.0, 1.4, 1.00, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqCutSeg, 2, "Cut · ±0.70 okt.",
            ExerciseType.EqCutFrequency,
            new EqFrequencySweepConfig("cut", 60, 14000, 6.0, 9.0, 1.8, 0.70, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqCutSeg, 3, "Cut · ±0.50 okt.",
            ExerciseType.EqCutFrequency,
            new EqFrequencySweepConfig("cut", 50, 15000, 4.0, 7.0, 2.2, 0.50, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);
        SeedExpandedLevel(db, "eq-frequency", eqCutSeg, 4, "Cut · ±0.36 okt.",
            ExerciseType.EqCutFrequency,
            new EqFrequencySweepConfig("cut", 40, 16000, 3.0, 5.0, 2.8, 0.36, AllMainCategories),
            EqSweepQuestionCount, EqSweepPassThreshold);

        Require(db, "eq-frequency", "boost", 2, "eq-frequency", "boost", 1);
        Require(db, "eq-frequency", "boost", 3, "eq-frequency", "boost", 2);
        Require(db, "eq-frequency", "boost", 4, "eq-frequency", "boost", 3);
        Require(db, "eq-frequency", "cut", 2, "eq-frequency", "cut", 1);
        Require(db, "eq-frequency", "cut", 3, "eq-frequency", "cut", 2);
        Require(db, "eq-frequency", "cut", 4, "eq-frequency", "cut", 3);

        // EX03: Stereo Panorama
        UpsertModule(db, "stereo-pan", "Stereo panorama",
            "Određivanje pozicije zvuka u stereo polju od -100 do +100", 3);
        SeedSource(db, "stereo-pan", MixedSourceSlug, "Nasumični izvori", 1);
        var panSeg = SeedSegment(db, "stereo-pan", "pan", "Pozicioniranje zvuka u stereo polju", 1);

        SeedExpandedLevel(db, "stereo-pan", panSeg, 1, "Tolerancija ±25",
            ExerciseType.StereoPan,
            new StereoPanConfig(-100, 100, 25, [AudioCategory.Vocal, AudioCategory.AcousticGuitar, AudioCategory.Drums], RequireMono: true),
            StereoPanQuestionCount, StereoPanPassThreshold);
        SeedExpandedLevel(db, "stereo-pan", panSeg, 2, "Tolerancija ±18",
            ExerciseType.StereoPan,
            new StereoPanConfig(-100, 100, 18, [AudioCategory.Vocal, AudioCategory.AcousticGuitar, AudioCategory.Drums], RequireMono: true),
            StereoPanQuestionCount, StereoPanPassThreshold);
        SeedExpandedLevel(db, "stereo-pan", panSeg, 3, "Tolerancija ±12",
            ExerciseType.StereoPan,
            new StereoPanConfig(-100, 100, 12, [AudioCategory.Vocal, AudioCategory.AcousticGuitar, AudioCategory.Drums], RequireMono: true),
            StereoPanQuestionCount, StereoPanPassThreshold);
        SeedExpandedLevel(db, "stereo-pan", panSeg, 4, "Tolerancija ±8",
            ExerciseType.StereoPan,
            new StereoPanConfig(-100, 100, 8, [AudioCategory.Vocal, AudioCategory.AcousticGuitar, AudioCategory.Drums], RequireMono: true),
            StereoPanQuestionCount, StereoPanPassThreshold);

        Require(db, "stereo-pan", "pan", 2, "stereo-pan", "pan", 1);
        Require(db, "stereo-pan", "pan", 3, "stereo-pan", "pan", 2);
        Require(db, "stereo-pan", "pan", 4, "stereo-pan", "pan", 3);

        // EX04: Gain Difference
        UpsertModule(db, "gain-difference", "Promjena glasnoće",
            "Procjena razlike u glasnoći procesiranog i izvornog zvuka u dB", 2);
        SeedSource(db, "gain-difference", MixedSourceSlug, "Nasumični izvori", 1);
        var gainSeg = SeedSegment(db, "gain-difference", "gain", "Detekcija razlike u dB", 1);

        SeedExpandedLevel(db, "gain-difference", gainSeg, 1, "Tolerancija ±2.5 dB",
            ExerciseType.GainDifference,
            new GainDifferenceConfig(-12, 12, 3.0, 2.5, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "gain-difference", gainSeg, 2, "Tolerancija ±1.5 dB",
            ExerciseType.GainDifference,
            new GainDifferenceConfig(-12, 12, 2.0, 1.5, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "gain-difference", gainSeg, 3, "Tolerancija ±1.0 dB",
            ExerciseType.GainDifference,
            new GainDifferenceConfig(-9, 9, 1.0, 1.0, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "gain-difference", gainSeg, 4, "Tolerancija ±0.5 dB",
            ExerciseType.GainDifference,
            new GainDifferenceConfig(-6, 6, 0.5, 0.5, AllMainCategories),
            SixQuestionCount, SixPassThreshold);

        Require(db, "gain-difference", "gain", 2, "gain-difference", "gain", 1);
        Require(db, "gain-difference", "gain", 3, "gain-difference", "gain", 2);
        Require(db, "gain-difference", "gain", 4, "gain-difference", "gain", 3);

        // EX05: EQ Match
        UpsertModule(db, "eq-match", "Usklađivanje EQ krivulje",
            "Rekonstrukcija ciljne EQ obrade pomoću parametarskih filtara", 7);
        SeedSource(db, "eq-match", MixedSourceSlug, "Nasumični izvori", 1);
        var eqMatchSeg = SeedSegment(db, "eq-match", "match", "Rekonstrukcija EQ krivulje", 1);

        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 1, "HPF ili LPF filtar",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass], 1, 1, 60, 10000, -12, 12, 0.7, 0.71, 2.5, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 2, "HPF, LPF ili Bell",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass, EqFilterTypes.Peaking], 1, 1, 60, 12000, -9, 9, 0.7, 3.0, 2.2, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 3, "2 različita filtra",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass, EqFilterTypes.Peaking], 2, 2, 60, 12000, -9, 9, 0.7, 3.0, 2.0, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 4, "Svi tipovi · do 2 filtra",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass, EqFilterTypes.Peaking, EqFilterTypes.HighShelf, EqFilterTypes.LowShelf], 1, 2, 60, 12000, -9, 9, 0.6, 3.5, 1.8, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 5, "Kombinacija 2–3 filtra",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass, EqFilterTypes.Peaking, EqFilterTypes.HighShelf, EqFilterTypes.LowShelf], 2, 3, 50, 14000, -9, 9, 0.5, 4.0, 1.6, AllMainCategories),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "eq-match", eqMatchSeg, 6, "Precizni multi-band EQ",
            ExerciseType.EqMatch,
            new EqMatchConfig([EqFilterTypes.HighPass, EqFilterTypes.LowPass, EqFilterTypes.Peaking, EqFilterTypes.HighShelf, EqFilterTypes.LowShelf], 2, 3, 40, 16000, -9, 9, 0.5, 4.0, 1.2, AllMainCategories),
            SixQuestionCount, SixPassThreshold);

        Require(db, "eq-match", "match", 2, "eq-match", "match", 1);
        Require(db, "eq-match", "match", 3, "eq-match", "match", 2);
        Require(db, "eq-match", "match", 4, "eq-match", "match", 3);
        Require(db, "eq-match", "match", 5, "eq-match", "match", 4);
        Require(db, "eq-match", "match", 6, "eq-match", "match", 5);

        // EX06: Delay Time Identification
        UpsertModule(db, "delay-time", "Vrijeme kašnjenja",
            "Prepoznavanje vremena kašnjenja (delay) između dvije ponuđene opcije", 6);
        SeedSource(db, "delay-time", MixedSourceSlug, "Nasumični izvori", 1);
        var delaySeg = SeedSegment(db, "delay-time", "delay", "Prepoznavanje delay vremena", 1);

        SeedExpandedLevel(db, "delay-time", delaySeg, 1, "Velika razlika (120–250 ms)",
            ExerciseType.DelayTimeChoice,
            new DelayTimeConfig(60, 500, 120, 250, 0.0, 0.40, null, [AudioCategory.Drums, AudioCategory.Vocal, AudioCategory.AcousticGuitar]),
            DelayQuestionCount, DelayPassThreshold);
        SeedExpandedLevel(db, "delay-time", delaySeg, 2, "Srednja razlika (70–140 ms)",
            ExerciseType.DelayTimeChoice,
            new DelayTimeConfig(50, 450, 70, 140, 0.0, 0.38, 6000, [AudioCategory.Drums, AudioCategory.Vocal, AudioCategory.AcousticGuitar]),
            DelayQuestionCount, DelayPassThreshold);
        SeedExpandedLevel(db, "delay-time", delaySeg, 3, "Manja razlika (40–90 ms)",
            ExerciseType.DelayTimeChoice,
            new DelayTimeConfig(40, 400, 40, 90, 0.0, 0.35, 5000, [AudioCategory.Drums, AudioCategory.Vocal, AudioCategory.AcousticGuitar]),
            DelayQuestionCount, DelayPassThreshold);
        SeedExpandedLevel(db, "delay-time", delaySeg, 4, "Fina razlika (20–50 ms)",
            ExerciseType.DelayTimeChoice,
            new DelayTimeConfig(30, 350, 20, 50, 0.0, 0.32, 4000, [AudioCategory.Drums, AudioCategory.Vocal, AudioCategory.AcousticGuitar]),
            DelayQuestionCount, DelayPassThreshold);

        Require(db, "delay-time", "delay", 2, "delay-time", "delay", 1);
        Require(db, "delay-time", "delay", 3, "delay-time", "delay", 2);
        Require(db, "delay-time", "delay", 4, "delay-time", "delay", 3);

        // EX07: Rekonstrukcija parametara kompresora
        UpsertModule(db, "compression-match", "Parametri kompresora",
            "Rekonstrukcija parametara kompresora (ratio, attack, release) uz A/B usporedbu", 9);
        SeedSource(db, "compression-match", MixedSourceSlug, "Nasumični izvori", 1);
        SeedPoolAsset(db, "compression-match", MixedSourceSlug, "drums",
            $"{CompressionMatchGenerator.PoolPrefix}drums.wav", 9746, AudioCategory.Drums,
            channelCount: 2, isPoolEligible: false);
        var compMatchSeg = SeedSegment(db, "compression-match", "comp-match", "Rekonstrukcija kompresije", 1);

        SeedExpandedLevel(db, "compression-match", compMatchSeg, 1, "Release (0 ms / 100 ms)",
            ExerciseType.CompressionMatch,
            new CompressorMatchConfig(
                [CompressorParamNames.Ratio, CompressorParamNames.Attack],
                [2, 4, 8], [0, 25, 50, 100], [0, 100],
                FixedRatio: 4, FixedAttackMs: 10, FixedReleaseMs: 50, FixedThresholdDb: -18, FixedKneeDb: 3,
                AllowOutputGain: true,
                AllowedCategories: [AudioCategory.Drums]),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "compression-match", compMatchSeg, 2, "Ratio (2:1 / 8:1)",
            ExerciseType.CompressionMatch,
            new CompressorMatchConfig(
                [CompressorParamNames.Attack, CompressorParamNames.Release],
                [2, 8], [0, 25, 50, 100], [0, 25, 50, 100],
                FixedRatio: 4, FixedAttackMs: 10, FixedReleaseMs: 50, FixedThresholdDb: -18, FixedKneeDb: 3,
                AllowOutputGain: true,
                AllowedCategories: [AudioCategory.Drums]),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "compression-match", compMatchSeg, 3, "Ratio + Attack",
            ExerciseType.CompressionMatch,
            new CompressorMatchConfig(
                [CompressorParamNames.Release],
                [2, 4, 8], [0, 25, 100], [0, 25, 50, 100],
                FixedRatio: 4, FixedAttackMs: 10, FixedReleaseMs: 50, FixedThresholdDb: -18, FixedKneeDb: 3,
                AllowOutputGain: true,
                AllowedCategories: [AudioCategory.Drums]),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "compression-match", compMatchSeg, 4, "Svi parametri (Ratio, Attack, Release)",
            ExerciseType.CompressionMatch,
            new CompressorMatchConfig(
                [],
                [2, 4, 8], [0, 25, 50, 100], [0, 25, 50, 100],
                FixedRatio: 4, FixedAttackMs: 10, FixedReleaseMs: 50, FixedThresholdDb: -18, FixedKneeDb: 3,
                AllowOutputGain: true,
                AllowedCategories: [AudioCategory.Drums]),
            SixQuestionCount, SixPassThreshold);

        Require(db, "compression-match", "comp-match", 2, "compression-match", "comp-match", 1);
        Require(db, "compression-match", "comp-match", 3, "compression-match", "comp-match", 2);
        Require(db, "compression-match", "comp-match", 4, "compression-match", "comp-match", 3);

        // EX08: Rough Mix Memory
        UpsertModule(db, "rough-mix", "Grubi miks",
            "Rekonstrukcija balansa 4 trake (bubnjevi, gitare, bas, vokal) po sjećanju", 10);
        SeedSource(db, "rough-mix", MixedSourceSlug, "Multitrack sesije", 1);

        foreach (var role in RoughMixStemRoles.Ordered)
        {
            SeedPoolAsset(db, "rough-mix", MixedSourceSlug, $"stem-song-01-{role}",
                $"pool/stems/song-01/{role}.wav", 9746,
                AudioCategory.FullMix, channelCount: 2, stemGroupKey: "song-01", stemRole: role);
        }

        var roughMixSeg = SeedSegment(db, "rough-mix", "mix", "Miks po sjećanju", 1);

        SeedExpandedLevel(db, "rough-mix", roughMixSeg, 1, "Tolerancija ≤ 3.5 dB",
            ExerciseType.RoughMixMemory,
            new RoughMixConfig(-24, 6, 12, 3.5, 9746, ["song-01"]),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "rough-mix", roughMixSeg, 2, "Tolerancija ≤ 2.8 dB",
            ExerciseType.RoughMixMemory,
            new RoughMixConfig(-24, 6, 15, 2.8, 9746, ["song-01"]),
            SixQuestionCount, SixPassThreshold);
        SeedExpandedLevel(db, "rough-mix", roughMixSeg, 3, "Tolerancija ≤ 2.2 dB",
            ExerciseType.RoughMixMemory,
            new RoughMixConfig(-24, 6, 18, 2.2, 9746, ["song-01"]),
            SixQuestionCount, SixPassThreshold);

        Require(db, "rough-mix", "mix", 2, "rough-mix", "mix", 1);
        Require(db, "rough-mix", "mix", 3, "rough-mix", "mix", 2);

        // EX09: Promjenjiva ekvalizacija (adaptivni EQ na ruzicastom sumu)
        UpsertModule(db, "adaptive-eq", "Promjenjiva ekvalizacija",
            "Prilagodljiva EQ vježba na ružičastom šumu — težina (dB) se dinamički prilagođava tvom uhu", 4);
        SeedSource(db, "adaptive-eq", MixedSourceSlug, "Ružičasti šum", 1);
        SeedAsset(db, "adaptive-eq", MixedSourceSlug, "full", "eq/pink-noise.flac", "audio/flac", 9746);

        var adaptiveBoostSeg = SeedSegment(db, "adaptive-eq", "boost", "Boost", 1);
        var adaptiveCutSeg = SeedSegment(db, "adaptive-eq", "cut", "Cut", 2);
        var adaptiveCombinedSeg = SeedSegment(db, "adaptive-eq", "combined", "Kombinirano", 3);

        SeedExpandedLevel(db, "adaptive-eq", adaptiveBoostSeg, 1, "Promjenjivo pojačanje",
            ExerciseType.AdaptiveEq,
            new AdaptiveEqConfig(AdaptiveEqDirections.Boost, All7, AdaptiveEqStaircase.DefaultLadderDb, ExerciseLimits.DefaultQ),
            AdaptiveEqQuestionCount, AdaptiveEqPassThreshold);
        SeedExpandedLevel(db, "adaptive-eq", adaptiveCutSeg, 1, "Promjenjivo gušenje",
            ExerciseType.AdaptiveEq,
            new AdaptiveEqConfig(AdaptiveEqDirections.Cut, All7, AdaptiveEqStaircase.DefaultLadderDb, ExerciseLimits.DefaultQ),
            AdaptiveEqQuestionCount, AdaptiveEqPassThreshold);
        SeedExpandedLevel(db, "adaptive-eq", adaptiveCombinedSeg, 1, "Promjenjiva kombinacija",
            ExerciseType.AdaptiveEq,
            new AdaptiveEqConfig(AdaptiveEqDirections.Combined, All7, AdaptiveEqStaircase.DefaultLadderDb, ExerciseLimits.DefaultQ),
            AdaptiveEqQuestionCount, AdaptiveEqPassThreshold);
    }

    private static void UpsertModule(AppDbContext db, string slug, string name, string description, int sort)
    {
        var id = SeedIds.Module(slug);
        var existing = db.Modules.Find(id);
        if (existing is null)
        {
            db.Modules.Add(new Module
            {
                Id = id,
                Slug = slug,
                Name = name,
                Description = description,
                SortOrder = sort,
                IsEnabledGlobally = true
            });
            return;
        }

        existing.Slug = slug;
        existing.Name = name;
        existing.Description = description;
        existing.SortOrder = sort;
    }

    private static void SeedSource(AppDbContext db, string module, string slug, string name, int sort)
    {
        Upsert(db.AudioSources, new AudioSource
        {
            Id = SeedIds.Source(module, slug),
            ModuleId = SeedIds.Module(module),
            Slug = slug,
            Name = name,
            SortOrder = sort,
            IsEnabled = true
        });
    }

    private static void SeedAsset(
        AppDbContext db, string module, string source, string variant,
        string storageKey, string mime, int durationMs)
    {
        Upsert(db.AudioAssets, new AudioAsset
        {
            Id = SeedIds.Asset(module, source, variant),
            AudioSourceId = SeedIds.Source(module, source),
            VariantSlug = variant,
            StorageKey = storageKey,
            MimeType = mime,
            DurationMs = durationMs,
            SampleRate = 44100,
            IsEnabled = true,
            IsPoolEligible = false,
            ChannelCount = 2
        });
    }

    private static void SeedPoolAsset(
        AppDbContext db, string module, string source, string variant,
        string storageKey, int durationMs, AudioCategory category,
        int channelCount = 2, string? stemGroupKey = null, string? stemRole = null,
        bool isPoolEligible = true)
    {
        Upsert(db.AudioAssets, new AudioAsset
        {
            Id = SeedIds.Asset(module, source, variant),
            AudioSourceId = SeedIds.Source(module, source),
            VariantSlug = variant,
            StorageKey = storageKey,
            MimeType = "audio/wav",
            DurationMs = durationMs,
            SampleRate = 44100,
            Category = category,
            ChannelCount = channelCount,
            StemGroupKey = stemGroupKey,
            StemRole = stemRole,
            IsPoolEligible = isPoolEligible,
            IsEnabled = true
        });
    }

    private static ExerciseSegment SeedSegment(AppDbContext db, string module, string key, string name, int sort)
    {
        var segment = new ExerciseSegment
        {
            Id = SeedIds.Segment(module, key),
            ModuleId = SeedIds.Module(module),
            Key = key,
            Name = name,
            SortOrder = sort
        };
        Upsert(db.ExerciseSegments, segment);
        return segment;
    }

    public static bool IsClassicSegment(string key) => key != IntroSegmentKey;

    public static bool FrequencyIntroAppliesTo(string moduleSlug, string sourceSlug) =>
        moduleSlug == "eq" && sourceSlug == StarterEqSourceSlug;

    public static bool IsMusicalEqSource(string moduleSlug, string sourceSlug) =>
        moduleSlug == "eq" && MusicalEqSourceSlugs.Contains(sourceSlug);

    private static void SeedEqLevel(
        AppDbContext db, string moduleSlug, ExerciseSegment segment, int number, string title,
        ExerciseType type, int[] frequencies, int[] gains,
        int? questionCount = null, int? passThreshold = null)
    {
        var config = new EqLevelConfig(frequencies, gains, ExerciseLimits.DefaultQ);
        Upsert(db.ExerciseLevels, new ExerciseLevel
        {
            Id = SeedIds.Level(moduleSlug, segment.Key, number),
            SegmentId = segment.Id,
            LevelNumber = number,
            Title = title,
            ExerciseType = type,
            ConfigJson = ExerciseConfig.SerializeEq(config),
            QuestionCount = questionCount ?? QuestionCount,
            PassThreshold = passThreshold ?? PassThreshold,
            IsEnabled = true
        });
    }

    private static void SeedCompressionLevel(
        AppDbContext db, ExerciseSegment segment, int number, string title, CompressionLevelConfig config,
        int? questionCount = null, int? passThreshold = null)
    {
        Upsert(db.ExerciseLevels, new ExerciseLevel
        {
            Id = SeedIds.Level("compression", segment.Key, number),
            SegmentId = segment.Id,
            LevelNumber = number,
            Title = title,
            ExerciseType = ExerciseType.CompressionChoice,
            ConfigJson = ExerciseConfig.SerializeCompression(config),
            QuestionCount = questionCount ?? QuestionCount,
            PassThreshold = passThreshold ?? PassThreshold,
            IsEnabled = true
        });
    }

    private static void SeedExpandedLevel<TConfig>(
        AppDbContext db, string moduleSlug, ExerciseSegment segment, int number, string title,
        ExerciseType type, TConfig config, int questionCount, int passThreshold)
    {
        Upsert(db.ExerciseLevels, new ExerciseLevel
        {
            Id = SeedIds.Level(moduleSlug, segment.Key, number),
            SegmentId = segment.Id,
            LevelNumber = number,
            Title = title,
            ExerciseType = type,
            ConfigJson = ExerciseConfig.Serialize(config),
            QuestionCount = questionCount,
            PassThreshold = passThreshold,
            IsEnabled = true
        });
    }

    private static void Require(
        AppDbContext db,
        string module, string segment, int level,
        string requiredModule, string requiredSegment, int requiredLevel)
    {
        Upsert(db.LevelUnlockRequirements, new LevelUnlockRequirement
        {
            Id = SeedIds.Unlock(module, segment, level),
            ExerciseLevelId = SeedIds.Level(module, segment, level),
            RequiredExerciseLevelId = SeedIds.Level(requiredModule, requiredSegment, requiredLevel),
            RequirementType = UnlockRequirementType.PassedLevel
        });
    }

    private static void Upsert<T>(DbSet<T> set, T entity) where T : class
    {
        var existing = set.Local.FirstOrDefault(e =>
            set.EntityType.FindPrimaryKey()!.Properties
                .All(p => Equals(p.PropertyInfo!.GetValue(e), p.PropertyInfo!.GetValue(entity))));

        if (existing is not null)
        {
            return;
        }

        var id = set.EntityType.FindPrimaryKey()!.Properties[0].PropertyInfo!.GetValue(entity);
        var tracked = set.Find(id);
        if (tracked is null)
        {
            set.Add(entity);
            return;
        }

        set.Entry(tracked).CurrentValues.SetValues(entity);
    }
}
