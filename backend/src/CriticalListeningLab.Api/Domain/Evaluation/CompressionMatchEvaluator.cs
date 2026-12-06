using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed class CompressionMatchEvaluator : IAnswerEvaluator
{
    public ExerciseType ExerciseType => ExerciseType.CompressionMatch;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseCompressorMatch(context.Level.ConfigJson);
        if (string.IsNullOrWhiteSpace(context.Question.TargetJson))
        {
            throw new InvalidOperationException("Nedostaju ciljni parametri kompresora.");
        }

        var target = JsonSerializer.Deserialize<CompressorMatchTarget>(
                         context.Question.TargetJson, ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("Neispravan TargetJson za CompressionMatch.");

        if (context.AnswerPayload is not { ValueKind: JsonValueKind.Object } payload)
        {
            throw new BadRequestException("Odgovor mora biti JSON objekt s parametrima kompresora.");
        }

        var locked = config.LockedParams
            .Select(p => p.Trim().ToLowerInvariant())
            .ToHashSet();

        var studentRatio = locked.Contains(CompressorParamNames.Ratio)
            ? config.FixedRatio
            : ReadRequiredDouble(payload, "ratio", config.AllowedRatios);

        var studentAttackMs = locked.Contains(CompressorParamNames.Attack)
            ? config.FixedAttackMs
            : ReadRequiredInt(payload, "attackMs", config.AllowedAttackMs);

        var studentReleaseMs = locked.Contains(CompressorParamNames.Release)
            ? config.FixedReleaseMs
            : ReadRequiredInt(payload, "releaseMs", config.AllowedReleaseMs);

        // Output gain je uvijek dopusten za A/B uskladivanje glasnoce i NIKAD ne ulazi u ocjenjivanje.
        double outputGainDb = 0.0;
        if (payload.TryGetProperty("outputGainDb", out var outEl)
            && outEl.ValueKind == JsonValueKind.Number
            && outEl.TryGetDouble(out var parsedOut)
            && double.IsFinite(parsedOut))
        {
            outputGainDb = Math.Clamp(Math.Round(parsedOut, 2), -24.0, 24.0);
        }

        var ratioMatch = Math.Abs(studentRatio - target.Ratio) < 1e-6;
        var attackMatch = studentAttackMs == target.AttackMs;
        var releaseMatch = studentReleaseMs == target.ReleaseMs;

        var isCorrect =
            (locked.Contains(CompressorParamNames.Ratio) || ratioMatch)
            && (locked.Contains(CompressorParamNames.Attack) || attackMatch)
            && (locked.Contains(CompressorParamNames.Release) || releaseMatch);

        var studentAnswer = new
        {
            ratio = studentRatio,
            attackMs = studentAttackMs,
            releaseMs = studentReleaseMs,
            outputGainDb
        };

        var evaluation = new
        {
            target = new
            {
                ratio = target.Ratio,
                attackMs = target.AttackMs,
                releaseMs = target.ReleaseMs,
                thresholdDb = target.ThresholdDb,
                kneeDb = target.KneeDb
            },
            student = studentAnswer,
            paramResults = new
            {
                ratio = ratioMatch,
                attack = attackMatch,
                release = releaseMatch
            },
            lockedParams = locked.OrderBy(p => p).ToList()
        };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: $"{studentRatio:0.#}:1/{studentAttackMs}ms/{studentReleaseMs}ms",
            StudentAnswerJson: JsonSerializer.Serialize(studentAnswer, ExerciseConfig.JsonOptions),
            EvaluationJson: JsonSerializer.Serialize(evaluation, ExerciseConfig.JsonOptions),
            CorrectTargetJson: context.Question.TargetJson);
    }

    private static double ReadRequiredDouble(JsonElement payload, string prop, IReadOnlyList<double> allowed)
    {
        if (!payload.TryGetProperty(prop, out var el)
            || el.ValueKind != JsonValueKind.Number
            || !el.TryGetDouble(out var value)
            || !double.IsFinite(value))
        {
            throw new BadRequestException($"Nedostaje brojčani parametar '{prop}'.");
        }

        if (!allowed.Any(a => Math.Abs(a - value) < 1e-6))
        {
            throw new BadRequestException($"Vrijednost {value} za '{prop}' nije dopuštena na ovoj razini.");
        }

        return value;
    }

    private static int ReadRequiredInt(JsonElement payload, string prop, IReadOnlyList<int> allowed)
    {
        if (!payload.TryGetProperty(prop, out var el)
            || el.ValueKind != JsonValueKind.Number
            || !el.TryGetInt32(out var value))
        {
            throw new BadRequestException($"Nedostaje cjelobrojni parametar '{prop}'.");
        }

        if (!allowed.Contains(value))
        {
            throw new BadRequestException($"Vrijednost {value} za '{prop}' nije dopuštena na ovoj razini.");
        }

        return value;
    }
}
