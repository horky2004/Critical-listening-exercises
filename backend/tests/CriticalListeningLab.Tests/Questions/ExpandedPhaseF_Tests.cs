using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Questions;

public sealed class ExpandedPhaseF_Tests
{
    private static List<AudioAsset> CreatePool() =>
    [
        new()
        {
            Id = Guid.NewGuid(),
            AudioSourceId = Guid.NewGuid(),
            VariantSlug = "full",
            StorageKey = "pool/drums.wav",
            MimeType = "audio/wav",
            DurationMs = 8000,
            SampleRate = 48_000,
            Category = AudioCategory.Drums,
            ChannelCount = 2,
            IsPoolEligible = true,
            IsEnabled = true
        }
    ];

    private static ExerciseLevel BuildLevel(CompressorMatchConfig config) => new()
    {
        Id = Guid.NewGuid(),
        SegmentId = Guid.NewGuid(),
        LevelNumber = 1,
        Title = "Compression Match Test",
        ExerciseType = ExerciseType.CompressionMatch,
        ConfigJson = ExerciseConfig.Serialize(config),
        QuestionCount = 6,
        PassThreshold = 4,
        IsEnabled = true
    };

    [Fact]
    public void CompressionMatch_generator_respects_locked_params_and_allowed_values()
    {
        var config = new CompressorMatchConfig(
            LockedParams: [CompressorParamNames.Attack, CompressorParamNames.Release],
            AllowedRatios: [2, 4, 8, 12],
            AllowedAttackMs: [0, 10, 30],
            AllowedReleaseMs: [50, 150, 300],
            FixedRatio: 4,
            FixedAttackMs: 10,
            FixedReleaseMs: 150,
            FixedThresholdDb: -18,
            FixedKneeDb: 3,
            AllowOutputGain: true,
            AllowedCategories: [AudioCategory.Drums]);

        var questions = new CompressionMatchGenerator().Generate(
            new QuestionGenerationContext(BuildLevel(config), 6, new Random(11), CreatePool()));

        questions.Count.ShouldBe(6);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeTrue();
            var target = JsonSerializer.Deserialize<CompressorMatchTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            config.AllowedRatios.ShouldContain(target.Ratio);
            target.AttackMs.ShouldBe(10);
            target.ReleaseMs.ShouldBe(150);
            target.ThresholdDb.ShouldBe(-18);
            target.KneeDb.ShouldBe(3);
        }
    }

    [Fact]
    public void CompressionMatch_evaluator_ignores_outputGainDb_and_locked_params()
    {
        var config = new CompressorMatchConfig(
            LockedParams: [CompressorParamNames.Release],
            AllowedRatios: [2, 4, 8],
            AllowedAttackMs: [0, 10, 30],
            AllowedReleaseMs: [50, 150, 300],
            FixedRatio: 4,
            FixedAttackMs: 10,
            FixedReleaseMs: 150,
            FixedThresholdDb: -18,
            FixedKneeDb: 3,
            AllowOutputGain: true,
            AllowedCategories: [AudioCategory.Drums]);

        var level = BuildLevel(config);
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            CorrectAnswerKey = "8:1/0ms/150ms",
            TargetJson = JsonSerializer.Serialize(
                new CompressorMatchTarget(Guid.NewGuid(), 8, 0, 150, -18, 3),
                ExerciseConfig.JsonOptions)
        };

        var evaluator = new CompressionMatchEvaluator();

        // Exact unlocked params + arbitrary outputGainDb (+9.5 dB) + ignored locked release -> MUST PASS
        var passPayload = JsonDocument.Parse(
            """{"ratio": 8, "attackMs": 0, "releaseMs": 999, "outputGainDb": 9.5}""").RootElement;
        var passResult = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, passPayload));
        passResult.IsCorrect.ShouldBeTrue();

        // Wrong unlocked attack -> MUST FAIL
        var failPayload = JsonDocument.Parse(
            """{"ratio": 8, "attackMs": 10, "releaseMs": 150, "outputGainDb": 0}""").RootElement;
        var failResult = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, failPayload));
        failResult.IsCorrect.ShouldBeFalse();

        // Disallowed ratio -> BadRequestException
        var badPayload = JsonDocument.Parse(
            """{"ratio": 5, "attackMs": 0, "releaseMs": 150}""").RootElement;
        Should.Throw<BadRequestException>(() =>
            evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, badPayload)));
    }

    [Fact]
    public void Compressor_dsp_deterministic_vector_matches_worklet_math()
    {
        // Deterministic impulse-like step at 48 kHz for cross-checking with frontend compressorMath.test.ts
        const int sr = 48_000;
        var left = new float[256];
        var right = new float[256];
        for (var i = 0; i < 256; i++)
        {
            left[i] = i < 128 ? 0.5f : 0.05f;
            right[i] = left[i];
        }

        var output = DspProcessors.ApplyCompressor(
            new StereoPcmBuffer(left, right, sr),
            ratio: 4.0,
            attackMs: 0,
            releaseMs: 50,
            thresholdDb: -18.0,
            kneeDb: 3.0,
            outputGainDb: 0.0);

        // At 0.5 peak (-6.02 dBFS), threshold -18 dB -> 11.98 dB over threshold -> ~-8.98 dB steady-state GR
        // After 128 samples (~2.67 ms > 5x 0.5 ms attack time constant), output should be heavily reduced (~0.18)
        output.Left[127].ShouldBeInRange(0.17f, 0.19f);
        // After release starts at i=128 (0.05 = -26 dBFS < -18 dB), gain recovers smoothly
        (output.Left[255] / 0.05f).ShouldBeGreaterThan(output.Left[128] / 0.05f);
    }
}
