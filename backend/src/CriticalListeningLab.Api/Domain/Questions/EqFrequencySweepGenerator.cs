using System.Globalization;
using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public abstract class EqFrequencySweepGeneratorBase(ExerciseType exerciseType, string direction) : IQuestionGenerator
{
    public ExerciseType ExerciseType { get; } = exerciseType;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseEqFrequencySweep(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(context.AssetPool, config.AllowedCategories);
        var logMin = Math.Log2(config.MinHz);
        var logMax = Math.Log2(config.MaxHz);

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);
            var logFreq = logMin + context.Random.NextDouble() * (logMax - logMin);
            var freqHz = Math.Round(Math.Pow(2.0, logFreq), 1);
            var gainMag = config.MinGainDb + context.Random.NextDouble() * (config.MaxGainDb - config.MinGainDb);
            var signedGain = direction == "cut" ? -Math.Round(gainMag, 1) : Math.Round(gainMag, 1);

            var target = new EqFrequencySweepTarget(asset.Id, direction, freqHz, signedGain, config.Q);
            var promptPayload = new
            {
                direction,
                minHz = 20.0,
                maxHz = 20000.0,
                toleranceOctaves = config.ToleranceOctaves,
                q = config.Q,
                referencePadDb = Features.Audio.Dsp.DspProcessors.EqReferencePadDb,
                sourceCategory = asset.Category?.ToString()
            };

            var promptText = direction == "cut"
                ? "Na kojoj je frekvenciji primijenjeno gušenje (cut)?"
                : "Na kojoj je frekvenciji primijenjeno pojačanje (boost)?";

            questions.Add(new GeneratedQuestion(
                Prompt: promptText,
                CorrectAnswerKey: freqHz.ToString("0.#", CultureInfo.InvariantCulture),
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

public sealed class EqBoostFrequencyGenerator()
    : EqFrequencySweepGeneratorBase(ExerciseType.EqBoostFrequency, "boost");

public sealed class EqCutFrequencyGenerator()
    : EqFrequencySweepGeneratorBase(ExerciseType.EqCutFrequency, "cut");
