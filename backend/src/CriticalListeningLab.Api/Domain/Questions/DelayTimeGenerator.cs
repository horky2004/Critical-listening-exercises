using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class DelayTimeGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.DelayTimeChoice;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseDelayTime(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(context.AssetPool, config.AllowedCategories);
        var sideSequence = BalancedAnswerSequence.Build(["a", "b"], context.QuestionCount, context.Random);

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);
            var (targetMs, distractorMs) = PickPair(config, context.Random);
            var correctKey = sideSequence[i];

            var leftMs = correctKey == "a" ? targetMs : distractorMs;
            var rightMs = correctKey == "b" ? targetMs : distractorMs;

            var options = new List<AnswerOption>
            {
                new("a", $"{leftMs} ms"),
                new("b", $"{rightMs} ms")
            };

            var target = new DelayTimeTarget(
                asset.Id,
                targetMs,
                distractorMs,
                config.Feedback,
                config.WetMix,
                config.LowPassHz,
                correctKey);

            var promptPayload = new
            {
                sourceCategory = asset.Category?.ToString(),
                feedback = config.Feedback,
                wetMix = config.WetMix
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Koje je vrijeme kašnjenja (delay) primijenjeno na zvuk?",
                CorrectAnswerKey: correctKey,
                Options: options,
                Eq: null,
                VariantSlug: null,
                PrimaryAssetId: asset.Id,
                PromptPayloadJson: JsonSerializer.Serialize(promptPayload, ExerciseConfig.JsonOptions),
                TargetJson: JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions),
                HasDryAudio: true));
        }

        return questions;
    }

    private static (int TargetMs, int DistractorMs) PickPair(DelayTimeConfig config, Random random)
    {
        const int step = 5;
        var minStep = (int)Math.Ceiling(config.MinDelayMs / (double)step);
        var maxStep = (int)Math.Floor(config.MaxDelayMs / (double)step);

        for (var attempt = 0; attempt < 32; attempt++)
        {
            var targetMs = minStep <= maxStep
                ? random.Next(minStep, maxStep + 1) * step
                : random.Next(config.MinDelayMs, config.MaxDelayMs + 1);

            var validDistractors = new List<int>();
            for (var s = minStep; s <= maxStep; s++)
            {
                var candidate = s * step;
                var diff = Math.Abs(candidate - targetMs);
                if (diff >= config.MinSeparationMs && diff <= config.MaxSeparationMs)
                {
                    validDistractors.Add(candidate);
                }
            }

            if (validDistractors.Count > 0)
            {
                return (targetMs, validDistractors[random.Next(validDistractors.Count)]);
            }
        }

        // Deterministicki fallback ako je raspon uzak
        var low = config.MinDelayMs;
        var high = Math.Min(config.MaxDelayMs, config.MinDelayMs + config.MinSeparationMs);
        return random.Next(2) == 0 ? (low, high) : (high, low);
    }
}
