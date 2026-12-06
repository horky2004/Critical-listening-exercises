using System.Globalization;
using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Questions;

public sealed class ExpandedPhaseD_Tests
{
    private static List<AudioAsset> CreatePool() =>
    [
        new()
        {
            Id = Guid.NewGuid(),
            AudioSourceId = Guid.NewGuid(),
            VariantSlug = "full",
            StorageKey = "pool/vocal-mono.wav",
            MimeType = "audio/wav",
            DurationMs = 8000,
            SampleRate = 48_000,
            Category = AudioCategory.Vocal,
            ChannelCount = 1,
            IsPoolEligible = true,
            IsEnabled = true
        },
        new()
        {
            Id = Guid.NewGuid(),
            AudioSourceId = Guid.NewGuid(),
            VariantSlug = "full",
            StorageKey = "pool/drums-stereo.wav",
            MimeType = "audio/wav",
            DurationMs = 8000,
            SampleRate = 48_000,
            Category = AudioCategory.Drums,
            ChannelCount = 2,
            IsPoolEligible = true,
            IsEnabled = true
        },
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

    private static ExerciseLevel BuildLevel(ExerciseType type, string configJson, int count = 6, int pass = 4) => new()
    {
        Id = Guid.NewGuid(),
        SegmentId = Guid.NewGuid(),
        LevelNumber = 1,
        Title = "Test Level",
        ExerciseType = type,
        ConfigJson = configJson,
        QuestionCount = count,
        PassThreshold = pass,
        IsEnabled = true
    };

    [Fact]
    public void StereoPan_generator_filters_mono_and_produces_targets_in_range()
    {
        var pool = CreatePool();
        var level = BuildLevel(
            ExerciseType.StereoPan,
            JsonSerializer.Serialize(new StereoPanConfig(
                MinPan: -100,
                MaxPan: 100,
                TolerancePan: 15,
                AllowedCategories: [AudioCategory.Vocal, AudioCategory.Drums],
                RequireMono: true), ExerciseConfig.JsonOptions));

        var questions = new StereoPanGenerator().Generate(
            new QuestionGenerationContext(level, 6, new Random(7), pool));

        questions.Count.ShouldBe(6);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeFalse();
            q.PrimaryAssetId.ShouldBe(pool[0].Id); // jedini mono asset
            var target = JsonSerializer.Deserialize<StereoPanTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            target.Pan.ShouldBeInRange(-100, 100);
        }
    }

    [Theory]
    [InlineData(-40, -55, 15, true)]
    [InlineData(-40, -25, 15, true)]
    [InlineData(-40, -24, 15, false)]
    [InlineData(0, 0, 5, true)]
    public void StereoPan_evaluator_respects_tolerance_boundaries(int targetPan, int studentPan, int tol, bool expected)
    {
        var level = BuildLevel(
            ExerciseType.StereoPan,
            JsonSerializer.Serialize(new StereoPanConfig(-100, 100, tol, [AudioCategory.Vocal]), ExerciseConfig.JsonOptions));
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            TargetJson = JsonSerializer.Serialize(new StereoPanTarget(Guid.NewGuid(), targetPan), ExerciseConfig.JsonOptions),
            CorrectAnswerKey = targetPan.ToString(CultureInfo.InvariantCulture)
        };
        var payload = JsonDocument.Parse($$"""{"pan": {{studentPan}}}""").RootElement;

        var result = new StereoPanEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, payload));
        result.IsCorrect.ShouldBe(expected);
    }

    [Fact]
    public void StereoPan_evaluator_rejects_out_of_range_pan()
    {
        var level = BuildLevel(
            ExerciseType.StereoPan,
            JsonSerializer.Serialize(new StereoPanConfig(-100, 100, 15, [AudioCategory.Vocal]), ExerciseConfig.JsonOptions));
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            TargetJson = JsonSerializer.Serialize(new StereoPanTarget(Guid.NewGuid(), 0), ExerciseConfig.JsonOptions),
            CorrectAnswerKey = "0"
        };
        var payload = JsonDocument.Parse("""{"pan": 120}""").RootElement;

        Should.Throw<BadRequestException>(() =>
            new StereoPanEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, payload)));
    }

    [Fact]
    public void GainDifference_generator_respects_min_abs_gain_and_step()
    {
        var pool = CreatePool();
        var level = BuildLevel(
            ExerciseType.GainDifference,
            JsonSerializer.Serialize(new GainDifferenceConfig(
                MinGainDb: -12,
                MaxGainDb: 12,
                MinAbsGainDb: 1.5,
                ToleranceDb: 2.0,
                AllowedCategories: [AudioCategory.FullMix]), ExerciseConfig.JsonOptions),
            count: 10);

        var questions = new GainDifferenceGenerator().Generate(
            new QuestionGenerationContext(level, 10, new Random(19), pool));

        questions.Count.ShouldBe(10);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeTrue();
            var target = JsonSerializer.Deserialize<GainDifferenceTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            target.GainDb.ShouldBeInRange(-12.0, 12.0);
            Math.Abs(target.GainDb).ShouldBeGreaterThanOrEqualTo(1.5);
            Math.Abs(target.GainDb * 2.0 - Math.Round(target.GainDb * 2.0)).ShouldBeLessThan(1e-6);
        }
    }

    [Fact]
    public void GainDifference_dsp_with_reference_pad_does_not_clip_at_plus_12_db()
    {
        var left = new float[512];
        var right = new float[512];
        for (var i = 0; i < left.Length; i++)
        {
            left[i] = MathF.Sin(2f * MathF.PI * 440f * i / 48_000f) * 0.99f;
            right[i] = left[i];
        }

        var source = new StereoPcmBuffer(left, right, 48_000);
        var rendered = DspProcessors.ApplyGainDifference(source, +12.0, DspProcessors.GainDifferenceReferencePadDb);

        var peak = Math.Max(rendered.Left.Max(MathF.Abs), rendered.Right.Max(MathF.Abs));
        peak.ShouldBeLessThanOrEqualTo(1.0f);
    }

    [Theory]
    [InlineData(6.0, 4.0, 2.0, true)]
    [InlineData(6.0, 8.0, 2.0, true)]
    [InlineData(6.0, 8.5, 2.0, false)]
    [InlineData(-4.5, -5.5, 1.0, true)]
    public void GainDifference_evaluator_respects_db_tolerance(double targetDb, double studentDb, double tol, bool expected)
    {
        var level = BuildLevel(
            ExerciseType.GainDifference,
            JsonSerializer.Serialize(new GainDifferenceConfig(-12, 12, 1.0, tol, [AudioCategory.FullMix]), ExerciseConfig.JsonOptions));
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            TargetJson = JsonSerializer.Serialize(new GainDifferenceTarget(Guid.NewGuid(), targetDb), ExerciseConfig.JsonOptions),
            CorrectAnswerKey = targetDb.ToString("0.#", CultureInfo.InvariantCulture)
        };
        var payload = JsonDocument.Parse(
            $$"""{"gainDb": {{studentDb.ToString(CultureInfo.InvariantCulture)}}}""").RootElement;

        var result = new GainDifferenceEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, payload));
        result.IsCorrect.ShouldBe(expected);
    }

    [Fact]
    public void DelayTime_generator_balances_sides_and_respects_separation()
    {
        var pool = CreatePool();
        var level = BuildLevel(
            ExerciseType.DelayTimeChoice,
            JsonSerializer.Serialize(new DelayTimeConfig(
                MinDelayMs: 60,
                MaxDelayMs: 400,
                MinSeparationMs: 40,
                MaxSeparationMs: 120,
                Feedback: 0.25,
                WetMix: 0.35,
                LowPassHz: 4500,
                AllowedCategories: [AudioCategory.Drums, AudioCategory.Vocal]), ExerciseConfig.JsonOptions),
            count: 10,
            pass: 8);

        var questions = new DelayTimeGenerator().Generate(
            new QuestionGenerationContext(level, 10, new Random(123), pool));

        questions.Count.ShouldBe(10);
        questions.Count(q => q.CorrectAnswerKey == "a").ShouldBe(5);
        questions.Count(q => q.CorrectAnswerKey == "b").ShouldBe(5);

        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeTrue();
            q.Options.Count.ShouldBe(2);
            var target = JsonSerializer.Deserialize<DelayTimeTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            target.TargetDelayMs.ShouldBeInRange(60, 400);
            target.DistractorDelayMs.ShouldBeInRange(60, 400);
            var sep = Math.Abs(target.TargetDelayMs - target.DistractorDelayMs);
            sep.ShouldBeInRange(40, 120);
        }
    }

    [Fact]
    public void DelayTime_dsp_places_echo_at_expected_sample_offset()
    {
        const int sr = 48_000;
        var left = new float[sr];
        var right = new float[sr];
        left[0] = 1.0f;
        right[0] = 1.0f;

        var delayed = DspProcessors.ApplyDelay(new StereoPcmBuffer(left, right, sr), delayMs: 100, feedback: 0.0, wetMix: 0.5, lowPassHz: null);
        // 100 ms at 48 kHz = 4800 samples
        delayed.Left[0].ShouldBeInRange(0.49f, 0.51f);
        delayed.Left[4800].ShouldBeInRange(0.49f, 0.51f);
        delayed.Left[2400].ShouldBe(0.0f, 1e-5f);
    }
}
