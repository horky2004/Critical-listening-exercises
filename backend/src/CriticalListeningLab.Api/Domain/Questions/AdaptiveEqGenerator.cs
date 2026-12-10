using System.Text.Json;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed class AdaptiveEqGenerator : IQuestionGenerator
{
    public ExerciseType ExerciseType => ExerciseType.AdaptiveEq;

    public IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context)
    {
        var config = ExerciseConfig.ParseAdaptiveEq(context.Level.ConfigJson);
        var initialState = new AdaptiveEqState(
            StepIndex: 0,
            CurrentMagnitudeDb: config.GainLadderDb[0],
            ConsecutiveCorrect: 0,
            ReversalCount: 0,
            ReversalsDb: []);

        return [GenerateNext(config, initialState, previousAnswerKeys: [], previousSignedGains: [], context.Random)];
    }

    public static GeneratedQuestion GenerateNext(
        AdaptiveEqConfig config,
        AdaptiveEqState state,
        IReadOnlyList<string> previousAnswerKeys,
        IReadOnlyList<double> previousSignedGains,
        Random random)
    {
        var isCombined = string.Equals(config.Direction, AdaptiveEqDirections.Combined, StringComparison.OrdinalIgnoreCase);
        var isCut = string.Equals(config.Direction, AdaptiveEqDirections.Cut, StringComparison.OrdinalIgnoreCase);

        // Sva tri načina koriste iste opcije odgovora (samo frekvencije); u kombiniranom načinu
        // audio obrada koristi pojačanje ili gušenje, ali student bira samo promijenjenu frekvenciju.
        var options = config.FrequenciesHz
            .Select(f => new AnswerOption(f.ToString(), FrequencyLabels.Hz(f)))
            .ToList();

        var key = PickNextKey(options, previousAnswerKeys, random);
        var frequency = int.Parse(key);

        double signedGain;
        if (isCombined)
        {
            var useBoost = PickNextIsBoost(previousSignedGains, random);
            signedGain = useBoost ? state.CurrentMagnitudeDb : -state.CurrentMagnitudeDb;
        }
        else
        {
            signedGain = isCut ? -state.CurrentMagnitudeDb : state.CurrentMagnitudeDb;
        }

        var payloadJson = JsonSerializer.Serialize(new
        {
            direction = config.Direction,
            magnitudeDb = state.CurrentMagnitudeDb,
            consecutiveCorrect = state.ConsecutiveCorrect,
            stepIndex = state.StepIndex,
            totalSteps = config.GainLadderDb.Count,
            minGainDb = config.GainLadderDb[^1],
            maxGainDb = config.GainLadderDb[0]
        }, ExerciseConfig.JsonOptions);

        return new GeneratedQuestion(
            Prompt: "Koja je frekvencija promijenjena?",
            CorrectAnswerKey: key,
            Options: options,
            Eq: new EqBandPrompt(frequency, signedGain, config.Q),
            VariantSlug: null,
            PromptPayloadJson: payloadJson);
    }

    private static bool PickNextIsBoost(IReadOnlyList<double> previousSignedGains, Random random)
    {
        if (previousSignedGains.Count >= 2)
        {
            var lastBoost = previousSignedGains[^1] > 0;
            var prevBoost = previousSignedGains[^2] > 0;
            if (lastBoost == prevBoost)
            {
                return !lastBoost;
            }
        }

        var boostCount = previousSignedGains.Count(g => g > 0);
        var cutCount = previousSignedGains.Count - boostCount;
        if (boostCount < cutCount) return true;
        if (cutCount < boostCount) return false;
        return random.Next(2) == 0;
    }

    private static string PickNextKey(
        IReadOnlyList<AnswerOption> options,
        IReadOnlyList<string> previousKeys,
        Random random)
    {
        var lastKey = previousKeys.Count > 0 ? previousKeys[^1] : null;
        var counts = options.ToDictionary(o => o.Key, _ => 0);
        foreach (var prev in previousKeys)
        {
            if (counts.ContainsKey(prev))
            {
                counts[prev]++;
            }
        }

        var candidates = options.Select(o => o.Key).ToList();
        if (lastKey is not null && candidates.Count > 1)
        {
            candidates = candidates.Where(k => k != lastKey).ToList();
        }

        var minCount = candidates.Min(k => counts[k]);
        var leastUsed = candidates.Where(k => counts[k] == minCount).ToList();
        return leastUsed[random.Next(leastUsed.Count)];
    }
}
