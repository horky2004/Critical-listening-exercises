namespace CriticalListeningLab.Api.Features.Scoring;

public sealed record CourseScoreSummary(
    double EarnedPoints,
    double MaxPoints,
    IReadOnlyList<CourseScoreCriterion> Criteria);

public sealed record CourseScoreCriterion(
    string Key,
    string Group,
    string Title,
    string Description,
    double EarnedPoints,
    double MaxPoints,
    bool IsCompleted,
    string? ProgressHint = null);
