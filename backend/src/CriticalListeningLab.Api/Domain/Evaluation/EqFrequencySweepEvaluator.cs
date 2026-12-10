using System.Globalization;
using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public abstract class EqFrequencySweepEvaluatorBase(ExerciseType exerciseType) : IAnswerEvaluator
{
    public ExerciseType ExerciseType { get; } = exerciseType;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseEqFrequencySweep(context.Level.ConfigJson);
        var target = JsonSerializer.Deserialize<EqFrequencySweepTarget>(
                         context.Question.TargetJson ?? "", ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("TargetJson nedostaje za EqFrequencySweep.");

        var studentHz = ExtractFrequencyHz(context);
        if (double.IsNaN(studentHz) || double.IsInfinity(studentHz) || studentHz < 20.0 || studentHz > 20000.0)
        {
            throw new BadRequestException("Odabrana frekvencija mora biti izmedu 20 Hz i 20000 Hz.");
        }

        var factor = Math.Pow(2.0, config.ToleranceOctaves);
        var lowerBoundExact = Math.Max(20.0, studentHz / factor);
        var upperBoundExact = Math.Min(20000.0, studentHz * factor);
        var octaveError = Math.Log2(studentHz / target.FrequencyHz);
        var isCorrect = target.FrequencyHz >= lowerBoundExact - 1e-9 && target.FrequencyHz <= upperBoundExact + 1e-9;

        var evaluation = new
        {
            studentFrequencyHz = Math.Round(studentHz, 1),
            targetFrequencyHz = target.FrequencyHz,
            gainDb = target.GainDb,
            q = target.Q,
            direction = target.Direction,
            octaveError = Math.Round(octaveError, 3),
            centsError = Math.Round(octaveError * 1200.0, 1),
            toleranceOctaves = config.ToleranceOctaves,
            lowerBoundHz = Math.Round(lowerBoundExact, 1),
            upperBoundHz = Math.Round(upperBoundExact, 1)
        };

        var studentPayload = new { frequencyHz = Math.Round(studentHz, 1) };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: Math.Round(studentHz, 1).ToString("0.#", CultureInfo.InvariantCulture),
            StudentAnswerJson: JsonSerializer.Serialize(studentPayload, ExerciseConfig.JsonOptions),
            EvaluationJson: JsonSerializer.Serialize(evaluation, ExerciseConfig.JsonOptions),
            CorrectTargetJson: context.Question.TargetJson);
    }

    private static double ExtractFrequencyHz(AnswerEvaluationContext context)
    {
        if (context.AnswerPayload is { ValueKind: JsonValueKind.Object } payload
            && payload.TryGetProperty("frequencyHz", out var prop)
            && prop.TryGetDouble(out var hz))
        {
            return hz;
        }

        if (!string.IsNullOrWhiteSpace(context.AnswerKey)
            && double.TryParse(context.AnswerKey, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new BadRequestException("Potrebno je poslati odabranu frekvenciju (frequencyHz).");
    }
}

public sealed class EqBoostFrequencyEvaluator() : EqFrequencySweepEvaluatorBase(ExerciseType.EqBoostFrequency);
public sealed class EqCutFrequencyEvaluator() : EqFrequencySweepEvaluatorBase(ExerciseType.EqCutFrequency);
