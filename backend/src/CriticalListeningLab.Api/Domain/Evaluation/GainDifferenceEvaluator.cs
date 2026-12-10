using System.Globalization;
using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed class GainDifferenceEvaluator : IAnswerEvaluator
{
    public ExerciseType ExerciseType => ExerciseType.GainDifference;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseGainDifference(context.Level.ConfigJson);
        var target = JsonSerializer.Deserialize<GainDifferenceTarget>(
                         context.Question.TargetJson ?? "", ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("TargetJson nedostaje za GainDifference.");

        var studentGainDb = ExtractGainDb(context);
        if (double.IsNaN(studentGainDb) || double.IsInfinity(studentGainDb)
            || studentGainDb < -12.0 || studentGainDb > 12.0)
        {
            throw new BadRequestException("Promjena glasnoce mora biti izmedu -12 dB i +12 dB.");
        }

        var rounded = Math.Round(studentGainDb, 1);
        var lowerBoundDb = Math.Round(Math.Max(-12.0, rounded - config.ToleranceDb), 2);
        var upperBoundDb = Math.Round(Math.Min(12.0, rounded + config.ToleranceDb), 2);
        var errorDb = Math.Round(rounded - target.GainDb, 2);
        var isCorrect = target.GainDb >= lowerBoundDb - 1e-9 && target.GainDb <= upperBoundDb + 1e-9;

        var evaluation = new
        {
            studentGainDb = rounded,
            targetGainDb = target.GainDb,
            errorDb,
            toleranceDb = config.ToleranceDb,
            lowerBoundDb,
            upperBoundDb
        };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: rounded.ToString("0.#", CultureInfo.InvariantCulture),
            StudentAnswerJson: JsonSerializer.Serialize(new { gainDb = rounded }, ExerciseConfig.JsonOptions),
            EvaluationJson: JsonSerializer.Serialize(evaluation, ExerciseConfig.JsonOptions),
            CorrectTargetJson: context.Question.TargetJson);
    }

    private static double ExtractGainDb(AnswerEvaluationContext context)
    {
        if (context.AnswerPayload is { ValueKind: JsonValueKind.Object } payload
            && payload.TryGetProperty("gainDb", out var prop)
            && prop.TryGetDouble(out var db))
        {
            return db;
        }

        if (!string.IsNullOrWhiteSpace(context.AnswerKey)
            && double.TryParse(context.AnswerKey, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new BadRequestException("Potrebno je poslati procijenjenu glasnocu (gainDb).");
    }
}
