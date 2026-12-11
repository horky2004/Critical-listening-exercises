namespace CriticalListeningLab.Api.Features.Scoring;

public interface ICourseScoringService
{
    Task<CourseScoreSummary> GetStudentScoreAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, CourseScoreSummary>> GetStudentScoresAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
