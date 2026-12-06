using System.Globalization;
using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class StereoPanGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.StereoPan;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseStereoPan(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(
            context.AssetPool, config.AllowedCategories, config.RequireMono);

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);
            // Koračamo po 5 pan jedinica za čistije i prirodnije ciljeve
            var minStep = (int)Math.Ceiling(config.MinPan / 5.0);
            var maxStep = (int)Math.Floor(config.MaxPan / 5.0);
            var targetPan = minStep <= maxStep
                ? context.Random.Next(minStep, maxStep + 1) * 5
                : context.Random.Next(config.MinPan, config.MaxPan + 1);

            var target = new StereoPanTarget(asset.Id, targetPan);
            var promptPayload = new
            {
                minPan = -100,
                maxPan = 100,
                tolerancePan = config.TolerancePan,
                sourceCategory = asset.Category?.ToString()
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Gdje se zvuk nalazi u stereo polju?",
                CorrectAnswerKey: targetPan.ToString(CultureInfo.InvariantCulture),
                Options: [],
                Eq: null,
                VariantSlug: null,
                PrimaryAssetId: asset.Id,
                PromptPayloadJson: JsonSerializer.Serialize(promptPayload, ExerciseConfig.JsonOptions),
                TargetJson: JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions),
                HasDryAudio: false));
        }

        return questions;
    }
}
