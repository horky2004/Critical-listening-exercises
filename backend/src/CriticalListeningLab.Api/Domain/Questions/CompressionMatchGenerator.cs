using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class CompressionMatchGenerator : IQuestionGenerator
{
    public const string PoolPrefix = "pool/compression-match/";

    public ExerciseType ExerciseType => ExerciseType.CompressionMatch;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseCompressorMatch(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(context.AssetPool, config.AllowedCategories)
            .Where(a => a.StorageKey.StartsWith(PoolPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (candidates.Count == 0)
        {
            throw new InvalidOperationException(
                $"Nema audio datoteka u {PoolPrefix} za Parametri kompresora.");
        }
        var locked = config.LockedParams
            .Select(p => p.Trim().ToLowerInvariant())
            .ToHashSet();

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);

            var ratio = locked.Contains(CompressorParamNames.Ratio)
                ? config.FixedRatio
                : config.AllowedRatios[context.Random.Next(config.AllowedRatios.Count)];

            var attackMs = locked.Contains(CompressorParamNames.Attack)
                ? config.FixedAttackMs
                : config.AllowedAttackMs[context.Random.Next(config.AllowedAttackMs.Count)];

            var releaseMs = locked.Contains(CompressorParamNames.Release)
                ? config.FixedReleaseMs
                : config.AllowedReleaseMs[context.Random.Next(config.AllowedReleaseMs.Count)];

            var target = new CompressorMatchTarget(
                asset.Id,
                ratio,
                attackMs,
                releaseMs,
                config.FixedThresholdDb,
                config.FixedKneeDb);

            var promptPayload = new
            {
                lockedParams = locked.OrderBy(p => p).ToList(),
                allowedRatios = config.AllowedRatios,
                allowedAttackMs = config.AllowedAttackMs,
                allowedReleaseMs = config.AllowedReleaseMs,
                fixedRatio = config.FixedRatio,
                fixedAttackMs = config.FixedAttackMs,
                fixedReleaseMs = config.FixedReleaseMs,
                fixedThresholdDb = config.FixedThresholdDb,
                fixedKneeDb = config.FixedKneeDb,
                allowOutputGain = true,
                sourceCategory = asset.Category?.ToString()
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Podesi parametre kompresora tako da tvoj zvuk odgovara procesiranom zvuku.",
                CorrectAnswerKey: $"{ratio:0.#}:1/{attackMs}ms/{releaseMs}ms",
                Options: [],
                Eq: null,
                VariantSlug: null,
                PrimaryAssetId: asset.Id,
                PromptPayloadJson: JsonSerializer.Serialize(promptPayload, ExerciseConfig.JsonOptions),
                TargetJson: JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions),
                HasDryAudio: true));
        }

        return questions;
    }
}
