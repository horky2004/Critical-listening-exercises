using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Questions;

public sealed class ExpandedPhaseG_Tests
{
    private static List<AudioAsset> CreateStemPool() =>
        RoughMixStemRoles.Ordered.Select(role => new AudioAsset
        {
            Id = Guid.NewGuid(),
            AudioSourceId = Guid.NewGuid(),
            VariantSlug = $"stem-{role}",
            StorageKey = $"pool/stems/song-01/{role}.wav",
            MimeType = "audio/wav",
            DurationMs = 8000,
            SampleRate = 48_000,
            Category = AudioCategory.FullMix,
            ChannelCount = 2,
            StemGroupKey = "song-01",
            StemRole = role,
            IsPoolEligible = true,
            IsEnabled = true
        }).ToList();

    private static ExerciseLevel BuildLevel(RoughMixConfig config) => new()
    {
        Id = Guid.NewGuid(),
        SegmentId = Guid.NewGuid(),
        LevelNumber = 1,
        Title = "Rough Mix Test",
        ExerciseType = ExerciseType.RoughMixMemory,
        ConfigJson = ExerciseConfig.Serialize(config),
        QuestionCount = 6,
        PassThreshold = 4,
        IsEnabled = true
    };

    [Fact]
    public void RoughMix_generator_produces_four_ordered_stems_and_respects_inter_stem_diff()
    {
        var config = new RoughMixConfig(
            MinGainDb: -12,
            MaxGainDb: 3,
            MaxInterStemDiffDb: 9,
            ToleranceRmsDb: 2.0,
            ClipDurationMs: 12000,
            AllowedStemGroups: ["song-01"]);

        var questions = new RoughMixGenerator().Generate(
            new QuestionGenerationContext(BuildLevel(config), 6, new Random(77), CreateStemPool()));

        questions.Count.ShouldBe(6);
        foreach (var q in questions)
        {
            q.HasDryAudio.ShouldBeFalse();
            q.Stems.ShouldNotBeNull();
            q.Stems!.Select(s => s.Role).ShouldBe(RoughMixStemRoles.Ordered);

            var target = JsonSerializer.Deserialize<RoughMixTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!;
            target.StemGroupKey.ShouldBe("song-01");
            target.Stems.Count.ShouldBe(4);
            var gains = target.Stems.Select(s => s.GainDb).ToList();
            gains.All(g => g >= -12.0 && g <= 3.0).ShouldBeTrue();
            (gains.Max() - gains.Min()).ShouldBeLessThanOrEqualTo(9.0 + 1e-6);
        }
    }

    [Fact]
    public void RoughMix_evaluator_is_invariant_to_global_loudness_offset()
    {
        var config = new RoughMixConfig(-18, 6, 12, 1.5, 12000, ["song-01"]);
        var level = BuildLevel(config);
        var target = new RoughMixTarget("song-01",
        [
            new RoughMixStemTarget("drums", Guid.NewGuid(), -3.0),
            new RoughMixStemTarget("guitar", Guid.NewGuid(), -6.0),
            new RoughMixStemTarget("bass", Guid.NewGuid(), -1.5),
            new RoughMixStemTarget("vocal", Guid.NewGuid(), 1.5)
        ]);
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            CorrectAnswerKey = "rough-mix",
            TargetJson = JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions)
        };

        var evaluator = new RoughMixEvaluator();

        // Identical relative balance shifted down by -4.0 dB across all 4 stems -> 0.0 dB relative RMS!
        var shiftedPayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-7.0,"guitar":-10.0,"bass":-5.5,"vocal":-2.5}}""").RootElement;
        var shiftedRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, shiftedPayload));
        shiftedRes.IsCorrect.ShouldBeTrue();

        var evalObj = JsonDocument.Parse(shiftedRes.EvaluationJson!).RootElement;
        evalObj.GetProperty("relativeRmsDb").GetDouble().ShouldBe(0.0, 1e-3);
        evalObj.GetProperty("meanOffsetDb").GetDouble().ShouldBe(-4.0, 1e-3);

        // Bad relative balance (vocal buried by -8 dB relative to others) -> fails
        var wrongPayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-3.0,"guitar":-6.0,"bass":-1.5,"vocal":-6.5}}""").RootElement;
        var wrongRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, wrongPayload));
        wrongRes.IsCorrect.ShouldBeFalse();
    }

    [Fact]
    public void RoughMix_evaluator_rejects_missing_stem_role()
    {
        var config = new RoughMixConfig(-18, 6, 12, 2.0, 12000, ["song-01"]);
        var level = BuildLevel(config);
        var target = new RoughMixTarget("song-01",
        [
            new RoughMixStemTarget("drums", Guid.NewGuid(), 0),
            new RoughMixStemTarget("guitar", Guid.NewGuid(), 0),
            new RoughMixStemTarget("bass", Guid.NewGuid(), 0),
            new RoughMixStemTarget("vocal", Guid.NewGuid(), 0)
        ]);
        var question = new TestSessionQuestion
        {
            PromptJson = "{}",
            CorrectAnswerKey = "rough-mix",
            TargetJson = JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions)
        };

        var incomplete = JsonDocument.Parse("""{"gainsDb":{"drums":0,"guitar":0,"bass":0}}""").RootElement;
        Should.Throw<BadRequestException>(() =>
            new RoughMixEvaluator().Evaluate(new AnswerEvaluationContext(level, question, null, incomplete)));
    }

    [Fact]
    public void MixStems_applies_summing_headroom_and_per_stem_gain()
    {
        const int sr = 48_000;
        var s1 = new StereoPcmBuffer(Enumerable.Repeat(0.25f, 128).ToArray(), Enumerable.Repeat(0.25f, 128).ToArray(), sr);
        var s2 = new StereoPcmBuffer(Enumerable.Repeat(0.25f, 128).ToArray(), Enumerable.Repeat(0.25f, 128).ToArray(), sr);

        var mixed = DspProcessors.MixStems([(s1, 0.0), (s2, 0.0)], summingHeadroomDb: -6.0);
        // (0.25 + 0.25) * 10^(-6/20) ~= 0.5 * 0.501187 ~= 0.2506
        mixed.Left[0].ShouldBeInRange(0.249f, 0.252f);
    }
}
