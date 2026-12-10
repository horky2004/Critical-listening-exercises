using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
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
    public void RoughMix_evaluator_measures_direct_fader_position_deviation()
    {
        var config = new RoughMixConfig(-24, 6, 12, 2.5, 12000, ["song-01"]);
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

        // Exact fader match -> 0.0 dB error, passes
        var exactPayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-3.0,"guitar":-6.0,"bass":-1.5,"vocal":1.5}}""").RootElement;
        var exactRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, exactPayload));
        exactRes.IsCorrect.ShouldBeTrue();
        var exactEval = JsonDocument.Parse(exactRes.EvaluationJson!).RootElement;
        exactEval.GetProperty("rmsErrorDb").GetDouble().ShouldBe(0.0, 1e-3);

        // Small per-fader deviations (+2.0, -2.0, +1.5, -1.5 -> RMS 1.77 dB <= 2.5 dB) -> passes
        var closePayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-1.0,"guitar":-8.0,"bass":0.0,"vocal":0.0}}""").RootElement;
        var closeRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, closePayload));
        closeRes.IsCorrect.ShouldBeTrue();
        var closeEval = JsonDocument.Parse(closeRes.EvaluationJson!).RootElement;
        var stems = closeEval.GetProperty("stems");
        stems[0].GetProperty("errorDb").GetDouble().ShouldBe(2.0, 1e-3);
        stems[1].GetProperty("errorDb").GetDouble().ShouldBe(-2.0, 1e-3);

        // Global shift down by -4.0 dB -> 4.0 dB RMS deviation > 2.5 dB -> fails
        var shiftedPayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-7.0,"guitar":-10.0,"bass":-5.5,"vocal":-2.5}}""").RootElement;
        var shiftedRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, shiftedPayload));
        shiftedRes.IsCorrect.ShouldBeFalse();
        var shiftedEval = JsonDocument.Parse(shiftedRes.EvaluationJson!).RootElement;
        shiftedEval.GetProperty("rmsErrorDb").GetDouble().ShouldBe(4.0, 1e-3);

        // Leaving all 4 faders at -24 dB starting position -> fails clearly
        var untouchedPayload = JsonDocument.Parse(
            """{"gainsDb":{"drums":-24.0,"guitar":-24.0,"bass":-24.0,"vocal":-24.0}}""").RootElement;
        var untouchedRes = evaluator.Evaluate(new AnswerEvaluationContext(level, question, null, untouchedPayload));
        untouchedRes.IsCorrect.ShouldBeFalse();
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
}
