using System.Text.Json;
using CriticalListeningLab.Api.Domain.Entities;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed record AnswerEvaluationContext(
    ExerciseLevel Level,
    TestSessionQuestion Question,
    string? AnswerKey,
    JsonElement? AnswerPayload);

public sealed record AnswerEvaluationResult(
    bool IsCorrect,
    string NormalizedAnswerKey,
    string? StudentAnswerJson,
    string? EvaluationJson,
    string? CorrectTargetJson);

public interface IAnswerEvaluator
{
    ExerciseType ExerciseType { get; }

    AnswerEvaluationResult Evaluate(AnswerEvaluationContext context);
}

public class AnswerEvaluatorResolver(IEnumerable<IAnswerEvaluator> evaluators)
{
    private readonly Dictionary<ExerciseType, IAnswerEvaluator> _evaluators =
        evaluators.ToDictionary(e => e.ExerciseType);

    public IAnswerEvaluator For(ExerciseType type) =>
        _evaluators.TryGetValue(type, out var evaluator)
            ? evaluator
            : throw new InvalidOperationException($"Nema evaluatora za {type}.");
}
