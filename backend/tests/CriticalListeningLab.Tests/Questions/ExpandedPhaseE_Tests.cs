using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Questions;

public sealed class ExpandedPhaseE_Tests
{
    private static List<AudioAsset> CreatePool() =>
    [
        new()
        {
            Id = Guid.NewGuid(),
            AudioSourceId = Guid.NewGuid(),
            VariantSlug = "full",
            StorageKey = "pool/full-mix.wav",
            MimeType = "audio/wav",
            DurationMs = 8000,
            SampleRate = 48_000,
            Category = AudioCategory.FullMix,
            ChannelCount = 2,
            IsPoolEligible = true,
            IsEnabled = true
        }
    ];

    private static ExerciseLevel BuildLevel(EqMatchConfig config) => new()
    {
        Id = Guid.NewGuid(),
        SegmentId = Guid.NewGuid(),
        LevelNumber = 1,
        Title = "EQ Match Test",
        ExerciseType = ExerciseType.EqMatch,
        ConfigJson = ExerciseConfig.Serialize(config),
        QuestionCount = 6,
        PassThreshold = 4,
        IsEnabled = true
    };

    [Fact]
    public void EqMatch_generator_respects_allowed_filter_types_and_bounds()
    {
        var config = new EqMatchConfig(
            AllowedFilterTypes: [EqFilterTypes.HighPass, EqFilterTypes.Peaking, EqFilterTypes.HighShelf],
            MinActiveFilters: 2,
            MaxActiveFilters: 3,
            MinHz: 60,
            MaxHz: 12000,
            MinGainDb: -9,
            MaxGainDb: 9,
            MinQ: 0.7,
            MaxQ: 3.0,
            ToleranceRmsDb: 1.5,
            AllowedCategories: [AudioCategory.FullMix]);

        var questions = new EqMatchGenerator().Generate(
            new QuestionGenerationContext(BuildLevel(config), 6, new Random(42), CreatePool()));

        questions.Count.ShouldBe(6);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeTrue();
            var target = JsonSerializer.Deserialize<EqMatchTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            target.Filters.Count.ShouldBeInRange(2, 3);
            foreach (var f in target.Filters)
            {
                config.AllowedFilterTypes.ShouldContain(f.Type);
                f.FrequencyHz.ShouldBeInRange(60, 12000);
                if (f.Type == EqFilterTypes.HighPass)
                {
                    f.GainDb.ShouldBe(0);
                }
                else
                {
                    f.GainDb.ShouldBeInRange(-9, 9);
                    Math.Abs(f.GainDb).ShouldBeGreaterThanOrEqualTo(3.0);
                }
            }
        }
    }

    [Fact]
    public void EqMatch_evaluator_passes_identical_or_close_curve_and_fails_distant_curve()
    {
        var config = new EqMatchConfig(
            AllowedFilterTypes: [EqFilterTypes.Peaking, EqFilterTypes.HighShelf],
            MinActiveFilters: 1,
            MaxActiveFilters: 2,
            MinHz: 60,
            MaxHz: 12000,
            MinGainDb: -12,
            MaxGainDb: 12,
            MinQ: 0.5,
            MaxQ: 4.0,
            ToleranceRmsDb: 1.5,
            AllowedCategories: [AudioCategory.FullMix]);

        var level = BuildLevel(config);
        var targetFilters = new[]
        {
            new EqFilterSpec(EqFilterTypes.Peaking, 1000, 6.0, 1.4),
            new EqFilterSpec(EqFilterTypes.HighShelf, 5000, -4.0, 0.707)
        };
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            CorrectAnswerKey = "eq-match",
            TargetJson = JsonSerializer.Serialize(new EqMatchTarget(Guid.NewGuid(), targetFilters), ExerciseConfig.JsonOptions)
        };

        var evaluator = new EqMatchEvaluator();

        // Identical curve -> 0.0 dB RMS -> correct
        var exactPayload = JsonDocument.Parse(
            JsonSerializer.Serialize(new { filters = targetFilters }, ExerciseConfig.JsonOptions)).RootElement;
        var exactResult = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, exactPayload));
        exactResult.IsCorrect.ShouldBeTrue();

        // Slightly offset curve -> still within 1.5 dB RMS
        var closeFilters = new[]
        {
            new EqFilterSpec(EqFilterTypes.Peaking, 1050, 5.5, 1.5),
            new EqFilterSpec(EqFilterTypes.HighShelf, 4800, -3.5, 0.707)
        };
        var closePayload = JsonDocument.Parse(
            JsonSerializer.Serialize(new { filters = closeFilters }, ExerciseConfig.JsonOptions)).RootElement;
        var closeResult = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, closePayload));
        closeResult.IsCorrect.ShouldBeTrue();

        // Opposite curve -> fails
        var wrongFilters = new[]
        {
            new EqFilterSpec(EqFilterTypes.Peaking, 250, -8.0, 1.0)
        };
        var wrongPayload = JsonDocument.Parse(
            JsonSerializer.Serialize(new { filters = wrongFilters }, ExerciseConfig.JsonOptions)).RootElement;
        var wrongResult = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, wrongPayload));
        wrongResult.IsCorrect.ShouldBeFalse();
    }

    [Fact]
    public void EqMatch_evaluator_rejects_disallowed_filter_type_or_too_many_bands()
    {
        var config = new EqMatchConfig(
            AllowedFilterTypes: [EqFilterTypes.Peaking],
            MinActiveFilters: 1,
            MaxActiveFilters: 1,
            MinHz: 60,
            MaxHz: 12000,
            MinGainDb: -12,
            MaxGainDb: 12,
            MinQ: 0.5,
            MaxQ: 4.0,
            ToleranceRmsDb: 1.5,
            AllowedCategories: [AudioCategory.FullMix]);

        var level = BuildLevel(config);
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            CorrectAnswerKey = "eq-match",
            TargetJson = JsonSerializer.Serialize(
                new EqMatchTarget(Guid.NewGuid(), [new EqFilterSpec(EqFilterTypes.Peaking, 1000, 6, 1.4)]),
                ExerciseConfig.JsonOptions)
        };
        var evaluator = new EqMatchEvaluator();

        var badType = JsonDocument.Parse(
            """{"filters":[{"type":"highpass","frequencyHz":120,"gainDb":0,"q":0.707}]}""").RootElement;
        Should.Throw<BadRequestException>(() =>
            evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, badType)));

        var tooMany = JsonDocument.Parse(
            """{"filters":[{"type":"peaking","frequencyHz":500,"gainDb":3,"q":1},{"type":"peaking","frequencyHz":2000,"gainDb":3,"q":1}]}""").RootElement;
        Should.Throw<BadRequestException>(() =>
            evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, tooMany)));
    }

    [Fact]
    public void Biquad_response_reference_points_match_expected_filter_shapes()
    {
        // High-pass at 200 Hz, Q=0.7071: ~-3 dB at 200 Hz, ~0 dB at 4 kHz, heavily attenuated at 40 Hz
        var hpf = new EqFilterSpec(EqFilterTypes.HighPass, 200, 0, 0.70710678);
        var hpfC = BiquadCoefficients.FromSpec(hpf, 44100);
        hpfC.MagnitudeDb(200, 44100).ShouldBe(-3.01, 0.05);
        hpfC.MagnitudeDb(4000, 44100).ShouldBe(0.0, 0.05);
        hpfC.MagnitudeDb(40, 44100).ShouldBeLessThan(-25.0);

        // Low-pass at 2000 Hz, Q=0.7071: ~-3 dB at 2 kHz, ~0 dB at 100 Hz
        var lpf = new EqFilterSpec(EqFilterTypes.LowPass, 2000, 0, 0.70710678);
        var lpfC = BiquadCoefficients.FromSpec(lpf, 44100);
        lpfC.MagnitudeDb(2000, 44100).ShouldBe(-3.01, 0.05);
        lpfC.MagnitudeDb(100, 44100).ShouldBe(0.0, 0.05);

        // High-shelf at 4000 Hz, +6 dB: ~0 dB at 100 Hz, ~+6 dB at 15 kHz
        var hs = new EqFilterSpec(EqFilterTypes.HighShelf, 4000, 6.0, 0.707);
        var hsC = BiquadCoefficients.FromSpec(hs, 44100);
        hsC.MagnitudeDb(100, 44100).ShouldBe(0.0, 0.1);
        hsC.MagnitudeDb(15000, 44100).ShouldBe(6.0, 0.35);

        // Low-shelf at 200 Hz, -6 dB: ~-6 dB at 20 Hz, ~0 dB at 4 kHz
        var ls = new EqFilterSpec(EqFilterTypes.LowShelf, 200, -6.0, 0.707);
        var lsC = BiquadCoefficients.FromSpec(ls, 44100);
        lsC.MagnitudeDb(20, 44100).ShouldBe(-6.0, 0.25);
        lsC.MagnitudeDb(4000, 44100).ShouldBe(0.0, 0.1);
    }
}
