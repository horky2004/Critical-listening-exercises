using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class EqMatchGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.EqMatch;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseEqMatch(context.Level.ConfigJson);
        var candidates = AssetPoolSelector.FilterByCategories(context.AssetPool, config.AllowedCategories);
        var allowedTypes = config.AllowedFilterTypes
            .Select(t => t.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();

        var questions = new List<GeneratedQuestion>(context.QuestionCount);
        for (var i = 0; i < context.QuestionCount; i++)
        {
            var asset = AssetPoolSelector.PickRandom(candidates, context.Random);
            var filterCount = context.Random.Next(config.MinActiveFilters, config.MaxActiveFilters + 1);
            var filters = GenerateFilters(config, allowedTypes, filterCount, context.Random);

            var target = new EqMatchTarget(asset.Id, filters);
            var promptPayload = new
            {
                allowedFilterTypes = allowedTypes,
                minActiveFilters = config.MinActiveFilters,
                maxActiveFilters = config.MaxActiveFilters,
                minHz = config.MinHz,
                maxHz = config.MaxHz,
                minGainDb = config.MinGainDb,
                maxGainDb = config.MaxGainDb,
                minQ = config.MinQ,
                maxQ = config.MaxQ,
                toleranceRmsDb = config.ToleranceRmsDb,
                referencePadDb = Features.Audio.Dsp.DspProcessors.EqReferencePadDb,
                sourceCategory = asset.Category?.ToString()
            };

            questions.Add(new GeneratedQuestion(
                Prompt: "Podesi EQ filtre tako da tvoj zvuk odgovara ciljnom zvuku.",
                CorrectAnswerKey: "eq-match",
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

    private static List<EqFilterSpec> GenerateFilters(
        EqMatchConfig config,
        List<string> allowedTypes,
        int count,
        Random random)
    {
        var chosenTypes = new List<string>(count);
        var shuffledTypes = allowedTypes.OrderBy(_ => random.Next()).ToList();

        for (var i = 0; i < count; i++)
        {
            // Preferiraj razlicite tipove filtara dok ih ima na raspolaganju
            var type = i < shuffledTypes.Count
                ? shuffledTypes[i]
                : allowedTypes[random.Next(allowedTypes.Count)];
            chosenTypes.Add(type);
        }

        var filters = new List<EqFilterSpec>(count);
        var usedLogFreqs = new List<double>();

        foreach (var type in chosenTypes)
        {
            var (loHz, hiHz) = TypeFrequencyBounds(type, config.MinHz, config.MaxHz);
            var freqHz = PickSeparatedFrequency(loHz, hiHz, usedLogFreqs, random);
            usedLogFreqs.Add(Math.Log2(freqHz));

            var gainDb = type is EqFilterTypes.HighPass or EqFilterTypes.LowPass
                ? 0.0
                : PickAudibleGain(config.MinGainDb, config.MaxGainDb, random);

            var q = type switch
            {
                EqFilterTypes.Peaking => PickQ(config.MinQ, config.MaxQ, random),
                EqFilterTypes.HighPass or EqFilterTypes.LowPass => 0.707,
                _ => 0.707
            };

            filters.Add(new EqFilterSpec(type, freqHz, gainDb, q));
        }

        return filters;
    }

    private static (double Lo, double Hi) TypeFrequencyBounds(string type, double minHz, double maxHz)
    {
        var (prefLo, prefHi) = type switch
        {
            EqFilterTypes.HighPass => (60.0, 500.0),
            EqFilterTypes.LowPass => (1500.0, 9000.0),
            EqFilterTypes.LowShelf => (80.0, 400.0),
            EqFilterTypes.HighShelf => (2000.0, 10000.0),
            _ => (minHz, maxHz)
        };

        var lo = Math.Clamp(prefLo, minHz, maxHz);
        var hi = Math.Clamp(prefHi, minHz, maxHz);
        return lo < hi ? (lo, hi) : (minHz, maxHz);
    }

    private static double PickSeparatedFrequency(
        double minHz,
        double maxHz,
        List<double> usedLog2Freqs,
        Random random)
    {
        var logMin = Math.Log2(minHz);
        var logMax = Math.Log2(maxHz);
        double bestHz = minHz;
        double bestMinDist = -1;

        for (var attempt = 0; attempt < 24; attempt++)
        {
            var logVal = logMin + random.NextDouble() * (logMax - logMin);
            var hz = RoundMusicalHz(Math.Pow(2.0, logVal));
            hz = Math.Clamp(hz, minHz, maxHz);

            var minDist = usedLog2Freqs.Count == 0
                ? double.MaxValue
                : usedLog2Freqs.Min(u => Math.Abs(u - Math.Log2(hz)));

            if (minDist >= 0.85)
            {
                return hz;
            }

            if (minDist > bestMinDist)
            {
                bestMinDist = minDist;
                bestHz = hz;
            }
        }

        return bestHz;
    }

    private static double PickAudibleGain(double minDb, double maxDb, Random random)
    {
        var validSteps = new List<double>();
        var start = (int)Math.Ceiling(minDb * 2.0);
        var end = (int)Math.Floor(maxDb * 2.0);
        for (var s = start; s <= end; s++)
        {
            var db = s / 2.0;
            if (Math.Abs(db) >= 3.0)
            {
                validSteps.Add(db);
            }
        }

        if (validSteps.Count == 0)
        {
            var val = minDb + random.NextDouble() * (maxDb - minDb);
            return Math.Round(val * 2.0) / 2.0;
        }

        return validSteps[random.Next(validSteps.Count)];
    }

    private static double PickQ(double minQ, double maxQ, Random random)
    {
        var logMin = Math.Log(minQ);
        var logMax = Math.Log(maxQ);
        var q = Math.Exp(logMin + random.NextDouble() * (logMax - logMin));
        return Math.Round(Math.Clamp(q, minQ, maxQ), 2);
    }

    private static double RoundMusicalHz(double hz) => hz switch
    {
        < 100 => Math.Round(hz / 5.0) * 5.0,
        < 500 => Math.Round(hz / 10.0) * 10.0,
        < 2000 => Math.Round(hz / 25.0) * 25.0,
        < 6000 => Math.Round(hz / 50.0) * 50.0,
        _ => Math.Round(hz / 100.0) * 100.0
    };
}
