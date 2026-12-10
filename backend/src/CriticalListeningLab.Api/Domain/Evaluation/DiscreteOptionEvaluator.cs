using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public abstract class DiscreteOptionEvaluatorBase(ExerciseType exerciseType) : IAnswerEvaluator
{
    public ExerciseType ExerciseType { get; } = exerciseType;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var key = context.AnswerKey;
        if (string.IsNullOrWhiteSpace(key)
            && context.AnswerPayload is { ValueKind: JsonValueKind.Object } payload
            && payload.TryGetProperty("optionKey", out var prop))
        {
            key = prop.GetString();
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new BadRequestException("Odgovor nije poslan.");
        }

        var prompt = JsonSerializer.Deserialize<QuestionPromptJson>(
                         context.Question.PromptJson, ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("PromptJson nije valjan.");

        if (prompt.AnswerOptions.All(o => o.Key != key))
        {
            throw new BadRequestException("Odgovor nije medu ponudenim opcijama.");
        }

        var isCorrect = string.Equals(key, context.Question.CorrectAnswerKey, StringComparison.Ordinal);

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: key,
            StudentAnswerJson: null,
            EvaluationJson: null,
            CorrectTargetJson: context.Question.TargetJson);
    }
}

public sealed class EqFrequencyEvaluator() : DiscreteOptionEvaluatorBase(ExerciseType.EqFrequency);
public sealed class EqFrequencyAndDirectionEvaluator() : DiscreteOptionEvaluatorBase(ExerciseType.EqFrequencyAndDirection);
public sealed class CompressionChoiceEvaluator() : DiscreteOptionEvaluatorBase(ExerciseType.CompressionChoice);
public sealed class DelayTimeChoiceEvaluator() : DiscreteOptionEvaluatorBase(ExerciseType.DelayTimeChoice);
public sealed class AdaptiveEqEvaluator() : DiscreteOptionEvaluatorBase(ExerciseType.AdaptiveEq);
