using System.Globalization;
using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed class StereoPanEvaluator : IAnswerEvaluator
{
    public ExerciseType ExerciseType => ExerciseType.StereoPan;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseStereoPan(context.Level.ConfigJson);
        var target = JsonSerializer.Deserialize<StereoPanTarget>(
                         context.Question.TargetJson ?? "", ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("TargetJson nedostaje za StereoPan.");

        var studentPan = ExtractPan(context);
        if (double.IsNaN(studentPan) || double.IsInfinity(studentPan) || studentPan < -100 || studentPan > 100)
        {
            throw new BadRequestException("Pan pozicija mora biti izmedu -100 i +100.");
        }

        var rounded = (int)Math.Round(studentPan);
        var lowerBoundPan = Math.Max(-100, rounded - config.TolerancePan);
        var upperBoundPan = Math.Min(100, rounded + config.TolerancePan);
        var error = rounded - target.Pan;
        var isCorrect = target.Pan >= lowerBoundPan && target.Pan <= upperBoundPan;

        var evaluation = new
        {
            studentPan = rounded,
            targetPan = target.Pan,
            error,
            tolerancePan = config.TolerancePan,
            lowerBoundPan,
            upperBoundPan
        };

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: rounded.ToString(CultureInfo.InvariantCulture),
            StudentAnswerJson: JsonSerializer.Serialize(new { pan = rounded }, ExerciseConfig.JsonOptions),
            EvaluationJson: JsonSerializer.Serialize(evaluation, ExerciseConfig.JsonOptions),
            CorrectTargetJson: context.Question.TargetJson);
    }

    private static double ExtractPan(AnswerEvaluationContext context)
    {
        if (context.AnswerPayload is { ValueKind: JsonValueKind.Object } payload
            && payload.TryGetProperty("pan", out var prop)
            && prop.TryGetDouble(out var pan))
        {
            return pan;
        }

        if (!string.IsNullOrWhiteSpace(context.AnswerKey)
            && double.TryParse(context.AnswerKey, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new BadRequestException("Potrebno je poslati odabranu pan poziciju (pan).");
    }
}
