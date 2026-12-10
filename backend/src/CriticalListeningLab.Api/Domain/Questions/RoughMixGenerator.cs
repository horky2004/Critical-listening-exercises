using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class RoughMixGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.RoughMixMemory;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseRoughMix(context.Level.ConfigJson);
        var groups = AssetPoolSelector.GroupStems(context.AssetPool, config.AllowedStemGroups);
        var groupKeys = groups.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var groupKey = groupKeys[context.Random.Next(groupKeys.Count)];
            var assets = groups[groupKey];
            var gains = PickBalancedStemGains(config, context.Random);

            var stemTargets = new List<RoughMixStemTarget>(RoughMixStemRoles.Ordered.Length);
            var stemRefs = new List<StemAudioRef>(RoughMixStemRoles.Ordered.Length);
            for (var s = 0; s < RoughMixStemRoles.Ordered.Length; s++)
            {
                var role = RoughMixStemRoles.Ordered[s];
                var asset = assets[s];
                stemTargets.Add(new RoughMixStemTarget(role, asset.Id, gains[s]));
                stemRefs.Add(new StemAudioRef(role, RoughMixStemRoles.LabelFor(role), asset.Id));
            }

            var target = new RoughMixTarget(groupKey, stemTargets);
            var promptPayload = new
            {
                minGainDb = config.MinGainDb,
                maxGainDb = config.MaxGainDb,
                toleranceRmsDb = config.ToleranceRmsDb,
                stemGroupKey = groupKey,
                summingHeadroomDb = AudioHeadroom.RoughMixSummingHeadroomDb
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Rekonstruiraj referentni miks pomoću 4 kanala.",
                CorrectAnswerKey: "rough-mix",
                Options: [],
                Eq: null,
                VariantSlug: null,
                PrimaryAssetId: assets[0].Id,
                PromptPayloadJson: JsonSerializer.Serialize(promptPayload, ExerciseConfig.JsonOptions),
                TargetJson: JsonSerializer.Serialize(target, ExerciseConfig.JsonOptions),
                HasDryAudio: false,
                Stems: stemRefs));
        }

        return questions;
    }

    private static double[] PickBalancedStemGains(RoughMixConfig config, Random random)
    {
        var minStep = (int)Math.Ceiling(config.MinGainDb * 2.0);
        var maxStep = (int)Math.Floor(config.MaxGainDb * 2.0);
        var maxDiff = config.MaxInterStemDiffDb;

        double[] best = [0, 0, 0, 0];
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var values = new double[RoughMixStemRoles.Ordered.Length];
            for (var s = 0; s < values.Length; s++)
            {
                values[s] = minStep <= maxStep
                    ? random.Next(minStep, maxStep + 1) / 2.0
                    : Math.Round((config.MinGainDb + random.NextDouble() * (config.MaxGainDb - config.MinGainDb)) * 2.0) / 2.0;
            }

            var spread = values.Max() - values.Min();
            best = values;

            var withinMaxDiff = maxDiff is null || spread <= maxDiff.Value + 1e-9;
            var audibleSpread = spread >= Math.Min(3.0, (config.MaxGainDb - config.MinGainDb) * 0.5);
            var audiblePeak = values.Max() >= Math.Max(config.MinGainDb, config.MaxGainDb - 10.0);
            if (withinMaxDiff && audibleSpread && audiblePeak)
            {
                return values;
            }
        }

        // Ako je maxDiff bio uzak, skaliraj raspon deterministicki unutar zadanih granica
        if (maxDiff is not null)
        {
            var lo = best.Min();
            for (var s = 0; s < best.Length; s++)
            {
                best[s] = Math.Clamp(Math.Round(Math.Min(best[s], lo + maxDiff.Value) * 2.0) / 2.0, config.MinGainDb, config.MaxGainDb);
            }
        }

        return best;
    }
}
