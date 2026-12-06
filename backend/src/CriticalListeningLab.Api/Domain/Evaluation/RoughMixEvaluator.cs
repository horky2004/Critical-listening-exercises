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

        // Mean-centered relativna RMS pogreska: ignorira globalni pomak glasnoce i ocjenjuje
        // iskljucivo relativni omjer 4 trake.
        var orderedTargets = RoughMixStemRoles.Ordered
            .Select(role => target.Stems.First(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var rawDiffs = new double[orderedTargets.Count];
        for (var i = 0; i < orderedTargets.Count; i++)
        {
            rawDiffs[i] = studentByRole[orderedTargets[i].Role] - orderedTargets[i].GainDb;
        }

        var meanOffset = rawDiffs.Average();
        var residuals = rawDiffs.Select(d => d - meanOffset).ToArray();
        var relativeRmsDb = Math.Sqrt(residuals.Select(r => r * r).Average());
        var isCorrect = relativeRmsDb <= config.ToleranceRmsDb + 1e-9;

        var stemComparisons = orderedTargets.Select((st, idx) => new
        {
            role = st.Role,
            label = RoughMixStemRoles.LabelFor(st.Role),
            targetGainDb = Math.Round(st.GainDb, 2),
            studentGainDb = studentByRole[st.Role],
            relativeErrorDb = Math.Round(residuals[idx], 2)
        }).ToList();

        var studentAnswer = new { gainsDb = studentByRole };
        var evaluation = new
        {
            relativeRmsDb = Math.Round(relativeRmsDb, 3),
            toleranceRmsDb = config.ToleranceRmsDb,
            meanOffsetDb = Math.Round(meanOffset, 2),
            stems = stemComparisons
        };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: $"{relativeRmsDb:0.00} dB RMS",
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
