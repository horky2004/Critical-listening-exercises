using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed class RoughMixEvaluator : IAnswerEvaluator
{
    public ExerciseType ExerciseType => ExerciseType.RoughMixMemory;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseRoughMix(context.Level.ConfigJson);
        if (string.IsNullOrWhiteSpace(context.Question.TargetJson))
        {
            throw new InvalidOperationException("Nedostaju ciljni Rough Mix parametri.");
        }

        var target = JsonSerializer.Deserialize<RoughMixTarget>(
                         context.Question.TargetJson, ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("Neispravan TargetJson za RoughMixMemory.");

        if (context.AnswerPayload is not { ValueKind: JsonValueKind.Object } payload
            || !payload.TryGetProperty("gainsDb", out var gainsEl)
            || gainsEl.ValueKind != JsonValueKind.Object)
        {
            throw new BadRequestException("Odgovor mora sadrzavati objekt 'gainsDb' s razinama sva 4 stema.");
        }

        var studentByRole = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in RoughMixStemRoles.Ordered)
        {
            if (!TryGetPropertyIgnoreCase(gainsEl, role, out var valEl)
                || valEl.ValueKind != JsonValueKind.Number
                || !valEl.TryGetDouble(out var gainDb)
                || !double.IsFinite(gainDb)
                || gainDb < -36.0
                || gainDb > 18.0)
            {
                throw new BadRequestException($"Nedostaje ili je neispravna dB razina za stem '{role}'.");
            }

            studentByRole[role] = Math.Round(gainDb, 2);
        }

        // Izravno odstupanje od tocne pozicije fadera u dB (ista skala kao kanali: -24 dB do +6 dB).
        var orderedTargets = RoughMixStemRoles.Ordered
            .Select(role => target.Stems.First(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var rawDiffs = new double[orderedTargets.Count];
        for (var i = 0; i < orderedTargets.Count; i++)
        {
            rawDiffs[i] = Math.Round(studentByRole[orderedTargets[i].Role] - orderedTargets[i].GainDb, 2);
        }

        var rmsErrorDb = Math.Sqrt(rawDiffs.Select(d => d * d).Average());
        var meanAbsErrorDb = rawDiffs.Select(Math.Abs).Average();
        var maxAbsErrorDb = rawDiffs.Select(Math.Abs).Max();
        var isCorrect = rmsErrorDb <= config.ToleranceRmsDb + 1e-9;

        var stemComparisons = orderedTargets.Select((st, idx) => new
        {
            role = st.Role,
            label = RoughMixStemRoles.LabelFor(st.Role),
            targetGainDb = Math.Round(st.GainDb, 2),
            studentGainDb = studentByRole[st.Role],
            errorDb = rawDiffs[idx],
            relativeErrorDb = rawDiffs[idx]
        }).ToList();

        var studentAnswer = new { gainsDb = studentByRole };
        var evaluation = new
        {
            rmsErrorDb = Math.Round(rmsErrorDb, 2),
            relativeRmsDb = Math.Round(rmsErrorDb, 2),
            meanAbsErrorDb = Math.Round(meanAbsErrorDb, 2),
            maxAbsErrorDb = Math.Round(maxAbsErrorDb, 2),
            toleranceRmsDb = config.ToleranceRmsDb,
            stems = stemComparisons
        };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: $"{rmsErrorDb:0.00} dB",
            StudentAnswerJson: JsonSerializer.Serialize(studentAnswer, ExerciseConfig.JsonOptions),
            EvaluationJson: JsonSerializer.Serialize(evaluation, ExerciseConfig.JsonOptions),
            CorrectTargetJson: context.Question.TargetJson);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
