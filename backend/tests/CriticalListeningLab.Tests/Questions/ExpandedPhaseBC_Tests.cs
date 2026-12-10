using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Questions;

public class ExpandedPhaseBC_Tests
{
    // -------------------------------------------------------------------------
    // 1. Typed config deserialization & validation for all 7 new config records
    // -------------------------------------------------------------------------

    [Fact]
    public void ExerciseConfig_Parse_roundtrips_all_seven_new_config_types()
    {
        var sweepBoost = new EqFrequencySweepConfig(
            "boost", 80, 12000, 6.0, 9.0, 1.4, 0.5, [AudioCategory.FullMix, AudioCategory.Drums]);
        var sweepCut = new EqFrequencySweepConfig(
            "cut", 100, 10000, 6.0, 10.0, 2.0, 0.5, [AudioCategory.AcousticGuitar]);
        var pan = new StereoPanConfig(-100, 100, 15, [AudioCategory.Vocal, AudioCategory.Guitar], RequireMono: true);
        var gain = new GainDifferenceConfig(-12, 12, 1.5, 1.0, [AudioCategory.FullMix]);
        var eqMatch = new EqMatchConfig(
            [EqFilterTypes.Peaking, EqFilterTypes.HighShelf, EqFilterTypes.LowPass],
            1, 3, 60, 12000, -12, 12, 0.5, 4.0, 1.5, [AudioCategory.FullMix]);
        var delay = new DelayTimeConfig(40, 600, 30, 120, 0.35, 0.4, 6000, [AudioCategory.Drums, AudioCategory.Vocal]);
        var compMatch = new CompressorMatchConfig(
            [CompressorParamNames.Release],
            [2, 4, 8],
            [0, 10, 30],
            [50, 150, 300],
            4, 10, 150, -18, 3, true,
            [AudioCategory.Drums]);
        var roughMix = new RoughMixConfig(-18, 6, 12, 2.0, 12000, ["song-01", "song-02"]);

        ExerciseConfig.Parse(ExerciseType.EqBoostFrequency, ExerciseConfig.Serialize(sweepBoost))
            .ShouldBeOfType<EqFrequencySweepConfig>().Direction.ShouldBe("boost");
        ExerciseConfig.Parse(ExerciseType.EqCutFrequency, ExerciseConfig.Serialize(sweepCut))
            .ShouldBeOfType<EqFrequencySweepConfig>().Direction.ShouldBe("cut");
        ExerciseConfig.Parse(ExerciseType.StereoPan, ExerciseConfig.Serialize(pan))
            .ShouldBeOfType<StereoPanConfig>().RequireMono.ShouldBeTrue();
        ExerciseConfig.Parse(ExerciseType.GainDifference, ExerciseConfig.Serialize(gain))
            .ShouldBeOfType<GainDifferenceConfig>().ToleranceDb.ShouldBe(1.0);
        ExerciseConfig.Parse(ExerciseType.EqMatch, ExerciseConfig.Serialize(eqMatch))
            .ShouldBeOfType<EqMatchConfig>().MaxActiveFilters.ShouldBe(3);
        ExerciseConfig.Parse(ExerciseType.DelayTimeChoice, ExerciseConfig.Serialize(delay))
            .ShouldBeOfType<DelayTimeConfig>().LowPassHz.ShouldBe(6000);
        ExerciseConfig.Parse(ExerciseType.CompressionMatch, ExerciseConfig.Serialize(compMatch))
            .ShouldBeOfType<CompressorMatchConfig>().FixedThresholdDb.ShouldBe(-18);
        ExerciseConfig.Parse(ExerciseType.RoughMixMemory, ExerciseConfig.Serialize(roughMix))
            .ShouldBeOfType<RoughMixConfig>().AllowedStemGroups.Count.ShouldBe(2);
    }

    [Fact]
    public void ExerciseConfig_Parse_rejects_invalid_configs_for_all_seven_new_types()
    {
        // EqFrequencySweep
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqBoostFrequency,
            ExerciseConfig.Serialize(new EqFrequencySweepConfig("sideways", 80, 8000, 6, 9, 1.4, 0.5, [AudioCategory.FullMix]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqBoostFrequency,
            ExerciseConfig.Serialize(new EqFrequencySweepConfig("boost", 10, 8000, 6, 9, 1.4, 0.5, [AudioCategory.FullMix]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqCutFrequency,
            ExerciseConfig.Serialize(new EqFrequencySweepConfig("cut", 100, 8000, 6, 9, 1.4, 0, [AudioCategory.FullMix]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqCutFrequency,
            ExerciseConfig.Serialize(new EqFrequencySweepConfig("cut", 100, 8000, 6, 9, 1.4, 0.5, []))));

        // StereoPan
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.StereoPan,
            ExerciseConfig.Serialize(new StereoPanConfig(-120, 100, 10, [AudioCategory.Vocal]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.StereoPan,
            ExerciseConfig.Serialize(new StereoPanConfig(-100, 100, 0, [AudioCategory.Vocal]))));

        // GainDifference
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.GainDifference,
            ExerciseConfig.Serialize(new GainDifferenceConfig(-15, 12, 1, 1, [AudioCategory.FullMix]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.GainDifference,
            ExerciseConfig.Serialize(new GainDifferenceConfig(-6, 6, 10, 1, [AudioCategory.FullMix]))));

        // EqMatch
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqMatch,
            ExerciseConfig.Serialize(new EqMatchConfig(["notch"], 1, 2, 60, 10000, -12, 12, 0.5, 4.0, 1.5, [AudioCategory.FullMix]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.EqMatch,
            ExerciseConfig.Serialize(new EqMatchConfig([EqFilterTypes.Peaking], 0, 2, 60, 10000, -12, 12, 0.5, 4.0, 1.5, [AudioCategory.FullMix]))));

        // DelayTimeChoice
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.DelayTimeChoice,
            ExerciseConfig.Serialize(new DelayTimeConfig(5, 500, 20, 100, 0.3, 0.4, null, [AudioCategory.Drums]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.DelayTimeChoice,
            ExerciseConfig.Serialize(new DelayTimeConfig(50, 500, 20, 100, 0.95, 0.4, null, [AudioCategory.Drums]))));

        // CompressionMatch
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.CompressionMatch,
            ExerciseConfig.Serialize(new CompressorMatchConfig(
                ["threshold"], [2, 4], [10], [100], 4, 10, 100, -18, 3, false, [AudioCategory.Drums]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.CompressionMatch,
            ExerciseConfig.Serialize(new CompressorMatchConfig(
                [], [0.5], [10], [100], 4, 10, 100, -18, 3, false, [AudioCategory.Drums]))));

        // RoughMixMemory
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.RoughMixMemory,
            ExerciseConfig.Serialize(new RoughMixConfig(-30, 6, null, 2.0, null, ["song-01"]))));
        Should.Throw<InvalidOperationException>(() => ExerciseConfig.Parse(
            ExerciseType.RoughMixMemory,
            ExerciseConfig.Serialize(new RoughMixConfig(-18, 6, null, 2.0, null, []))));
    }

    // -------------------------------------------------------------------------
    // 2. EqBoostFrequencyGenerator & EqCutFrequencyGenerator
    // -------------------------------------------------------------------------

    [Fact]
    public void EqSweep_generators_are_deterministic_log_distributed_hide_target_and_filter_categories()
    {
        var allowed = new[] { AudioCategory.FullMix, AudioCategory.Drums };
        var pool = BuildAssetPool();

        var boostConfig = new EqFrequencySweepConfig("boost", 80, 12000, 6.0, 9.0, 1.4, 0.5, allowed);
        var cutConfig = new EqFrequencySweepConfig("cut", 80, 12000, 6.0, 9.0, 1.8, 0.5, allowed);

        var boostLevel = BuildLevel(ExerciseType.EqBoostFrequency, ExerciseConfig.Serialize(boostConfig));
        var cutLevel = BuildLevel(ExerciseType.EqCutFrequency, ExerciseConfig.Serialize(cutConfig));

        var boostGen = new EqBoostFrequencyGenerator();
        var cutGen = new EqCutFrequencyGenerator();

        // Determinism with identical seed
        var run1 = boostGen.Generate(new QuestionGenerationContext(boostLevel, 20, new Random(12345), pool));
        var run2 = boostGen.Generate(new QuestionGenerationContext(boostLevel, 20, new Random(12345), pool));

        run1.Count.ShouldBe(20);
        for (var i = 0; i < 20; i++)
        {
            run1[i].TargetJson.ShouldBe(run2[i].TargetJson);
            run1[i].PromptPayloadJson.ShouldBe(run2[i].PromptPayloadJson);
            run1[i].PrimaryAssetId.ShouldBe(run2[i].PrimaryAssetId);
            run1[i].CorrectAnswerKey.ShouldBe(run2[i].CorrectAnswerKey);
        }

        // Large sample to verify log-space distribution rather than linear clustering near top
        var boostMany = boostGen.Generate(new QuestionGenerationContext(boostLevel, 500, new Random(99), pool));
        var cutMany = cutGen.Generate(new QuestionGenerationContext(cutLevel, 500, new Random(77), pool));

        var allowedIds = pool
            .Where(a => a.IsEnabled && a.Category is AudioCategory.FullMix or AudioCategory.Drums)
            .Select(a => a.Id)
            .ToHashSet();

        VerifySweepQuestions(boostMany, expectedDirection: "boost", boostConfig, allowedIds);
        VerifySweepQuestions(cutMany, expectedDirection: "cut", cutConfig, allowedIds);
    }

    private static void VerifySweepQuestions(
        IReadOnlyList<GeneratedQuestion> questions,
        string expectedDirection,
        EqFrequencySweepConfig config,
        HashSet<Guid> allowedAssetIds)
    {
        var freqs = new List<double>(questions.Count);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeTrue();
            q.Options.ShouldBeEmpty();
            q.Eq.ShouldBeNull();
            q.PrimaryAssetId.ShouldNotBeNull();
            allowedAssetIds.ShouldContain(q.PrimaryAssetId.Value);

            // PromptPayloadJson must NOT leak target frequency or gain
            q.PromptPayloadJson.ShouldNotBeNullOrWhiteSpace();
            using (var payloadDoc = JsonDocument.Parse(q.PromptPayloadJson!))
            {
                var root = payloadDoc.RootElement;
                root.TryGetProperty("frequencyHz", out _).ShouldBeFalse();
                root.TryGetProperty("targetFrequencyHz", out _).ShouldBeFalse();
                root.TryGetProperty("gainDb", out _).ShouldBeFalse();
                root.GetProperty("direction").GetString().ShouldBe(expectedDirection);
                root.GetProperty("toleranceOctaves").GetDouble().ShouldBe(config.ToleranceOctaves);
            }

            // TargetJson holds exact target
            q.TargetJson.ShouldNotBeNullOrWhiteSpace();
            var target = JsonSerializer.Deserialize<EqFrequencySweepTarget>(q.TargetJson!, ExerciseConfig.JsonOptions);
            target.ShouldNotBeNull();
            target.AssetId.ShouldBe(q.PrimaryAssetId.Value);
            target.Direction.ShouldBe(expectedDirection);
            target.FrequencyHz.ShouldBeInRange(config.MinHz, config.MaxHz);
            target.Q.ShouldBe(config.Q);

            if (expectedDirection == "boost")
            {
                target.GainDb.ShouldBeInRange(config.MinGainDb, config.MaxGainDb);
            }
            else
            {
                target.GainDb.ShouldBeInRange(-config.MaxGainDb, -config.MinGainDb);
            }

            freqs.Add(target.FrequencyHz);
        }

        // Log-space check: geometric mean of [80, 12000] is ~980 Hz, linear midpoint is 6040 Hz.
        // Mean in log2 space should sit near the log-midpoint, and median should be far below the linear midpoint.
        freqs.Sort();
        var median = freqs[freqs.Count / 2];
        var geometricMean = Math.Sqrt(config.MinHz * config.MaxHz);
        var expectedLogMid = (Math.Log2(config.MinHz) + Math.Log2(config.MaxHz)) / 2.0;
        var actualLogMean = freqs.Average(f => Math.Log2(f));

        Math.Abs(actualLogMean - expectedLogMid).ShouldBeLessThan(0.4);
        median.ShouldBeInRange(geometricMean * 0.55, geometricMean * 1.8);
        median.ShouldBeLessThan((config.MinHz + config.MaxHz) / 3.0);
        freqs.Count(f => f < geometricMean).ShouldBeInRange(180, 320);
    }

    // -------------------------------------------------------------------------
    // 4. EqBoostFrequencyEvaluator & EqCutFrequencyEvaluator
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(1000.0, true)]
    [InlineData(708.0, true)]
    [InlineData(1414.0, true)]
    [InlineData(700.0, false)]
    [InlineData(1420.0, false)]
    public void EqSweep_evaluators_enforce_exact_octave_tolerance_boundaries(double studentHz, bool expectedCorrect)
    {
        var boostConfig = new EqFrequencySweepConfig("boost", 80, 12000, 6.0, 9.0, 1.4, 0.5, [AudioCategory.FullMix]);
        var cutConfig = new EqFrequencySweepConfig("cut", 80, 12000, 6.0, 9.0, 1.4, 0.5, [AudioCategory.FullMix]);

        var boostLevel = BuildLevel(ExerciseType.EqBoostFrequency, ExerciseConfig.Serialize(boostConfig));
        var cutLevel = BuildLevel(ExerciseType.EqCutFrequency, ExerciseConfig.Serialize(cutConfig));

        var boostQuestion = BuildSweepQuestion(new EqFrequencySweepTarget(Guid.NewGuid(), "boost", 1000.0, 9.0, 1.4));
        var cutQuestion = BuildSweepQuestion(new EqFrequencySweepTarget(Guid.NewGuid(), "cut", 1000.0, -9.0, 1.4));

        var payload = JsonDocument.Parse($$"""{"frequencyHz": {{studentHz.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""").RootElement;

        var boostResult = new EqBoostFrequencyEvaluator().Evaluate(
            new AnswerEvaluationContext(boostLevel, boostQuestion, null, payload));
        var cutResult = new EqCutFrequencyEvaluator().Evaluate(
            new AnswerEvaluationContext(cutLevel, cutQuestion, null, payload));

        boostResult.IsCorrect.ShouldBe(expectedCorrect);
        cutResult.IsCorrect.ShouldBe(expectedCorrect);

        // Verify evaluation JSON contains octave/cents error and target frequency
        boostResult.EvaluationJson.ShouldNotBeNullOrWhiteSpace();
        boostResult.CorrectTargetJson.ShouldBe(boostQuestion.TargetJson);
        using var evalDoc = JsonDocument.Parse(boostResult.EvaluationJson!);
        var root = evalDoc.RootElement;
        root.GetProperty("targetFrequencyHz").GetDouble().ShouldBe(1000.0);
        root.GetProperty("studentFrequencyHz").GetDouble().ShouldBe(studentHz);
        root.GetProperty("toleranceOctaves").GetDouble().ShouldBe(0.5);

        var expectedOctaves = Math.Round(Math.Log2(studentHz / 1000.0), 3);
        var expectedCents = Math.Round(Math.Log2(studentHz / 1000.0) * 1200.0, 1);
        root.GetProperty("octaveError").GetDouble().ShouldBe(expectedOctaves);
        root.GetProperty("centsError").GetDouble().ShouldBe(expectedCents);
        var factor = Math.Pow(2.0, 0.5);
        root.GetProperty("lowerBoundHz").GetDouble().ShouldBe(Math.Round(Math.Max(20.0, studentHz / factor), 1));
        root.GetProperty("upperBoundHz").GetDouble().ShouldBe(Math.Round(Math.Min(20000.0, studentHz * factor), 1));
    }

    [Theory]
    [InlineData(19.9)]
    [InlineData(0.0)]
    [InlineData(-50.0)]
    [InlineData(20000.1)]
    [InlineData(25000.0)]
    public void EqSweep_evaluators_reject_out_of_range_frequencies(double invalidHz)
    {
        var config = new EqFrequencySweepConfig("boost", 80, 12000, 6.0, 9.0, 1.4, 0.5, [AudioCategory.FullMix]);
        var level = BuildLevel(ExerciseType.EqBoostFrequency, ExerciseConfig.Serialize(config));
        var question = BuildSweepQuestion(new EqFrequencySweepTarget(Guid.NewGuid(), "boost", 1000.0, 9.0, 1.4));
        var payload = JsonDocument.Parse($$"""{"frequencyHz": {{invalidHz.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""").RootElement;

        Should.Throw<BadRequestException>(() =>
            new EqBoostFrequencyEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, payload)));
        Should.Throw<BadRequestException>(() =>
            new EqCutFrequencyEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, payload)));
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static ExerciseLevel BuildLevel(ExerciseType type, string configJson) => new()
    {
        Id = Guid.NewGuid(),
        SegmentId = Guid.NewGuid(),
        LevelNumber = 1,
        Title = "Test Level",
        ExerciseType = type,
        ConfigJson = configJson,
        QuestionCount = 10,
        PassThreshold = 8,
        IsEnabled = true
    };

    private static TestSessionQuestion BuildSweepQuestion(EqFrequencySweepTarget target) => new()
    {
        Id = Guid.NewGuid(),
        TestSessionId = Guid.NewGuid(),
        QuestionIndex = 1,
        PromptJson = "{}",
        CorrectAnswerKey = "1000",
        TargetJson = JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions)
    };

    private static List<AudioAsset> BuildAssetPool() =>
    [
        MakeAsset(AudioCategory.FullMix, enabled: true),
        MakeAsset(AudioCategory.FullMix, enabled: true),
        MakeAsset(AudioCategory.Drums, enabled: true),
        MakeAsset(AudioCategory.Drums, enabled: false),      // disabled: must not be selected
        MakeAsset(AudioCategory.Vocal, enabled: true),       // disallowed category: must not be selected
        MakeAsset(AudioCategory.Bass, enabled: true),        // disallowed category: must not be selected
    ];

    private static AudioAsset MakeAsset(AudioCategory category, bool enabled) => new()
    {
        Id = Guid.NewGuid(),
        AudioSourceId = Guid.NewGuid(),
        VariantSlug = "full",
        StorageKey = $"pool/{category.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}.wav",
        MimeType = "audio/wav",
        DurationMs = 8000,
        SampleRate = 44100,
        Category = category,
        ChannelCount = 2,
        IsPoolEligible = true,
        IsEnabled = enabled
    };
}
