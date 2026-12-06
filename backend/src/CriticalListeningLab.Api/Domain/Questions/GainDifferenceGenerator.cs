using System.Globalization;
using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class GainDifferenceGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.GainDifference;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseGainDifference(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(context.AssetPool, config.AllowedCategories);

        // Generiramo dopustene korake od 0.5 dB unutar [MinGainDb, MaxGainDb] koji zadovoljavaju MinAbsGainDb
        var validSteps = new List<double>();
        var start = (int)Math.Ceiling(config.MinGainDb * 2.0);
        var end = (int)Math.Floor(config.MaxGainDb * 2.0);
        for (var s = start; s <= end; s++)
        {
            var val = s / 2.0;
            if (Math.Abs(val) >= config.MinAbsGainDb - 1e-9)
            {
                validSteps.Add(val);
            }
        }

        if (validSteps.Count == 0)
        {
            validSteps.Add(config.MaxGainDb);
        }

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);
            var targetGainDb = validSteps[context.Random.Next(validSteps.Count)];

            var target = new GainDifferenceTarget(asset.Id, targetGainDb);
            var promptPayload = new
            {
                minGainDb = -12.0,
                maxGainDb = 12.0,
                toleranceDb = config.ToleranceDb,
                referencePadDb = Features.Audio.Dsp.DspProcessors.GainDifferenceReferencePadDb,
                sourceCategory = asset.Category?.ToString()
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Za koliko je dB promijenjena glasnoća procesiranog zvuka?",
                CorrectAnswerKey: targetGainDb.ToString("0.#", CultureInfo.InvariantCulture),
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
