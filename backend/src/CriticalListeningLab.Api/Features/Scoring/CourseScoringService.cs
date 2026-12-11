using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Features.Scoring;

public class CourseScoringService(AppDbContext db) : ICourseScoringService
{
    public async Task<CourseScoreSummary> GetStudentScoreAsync(Guid userId, CancellationToken ct)
    {
        var scores = await GetStudentScoresAsync([userId], ct);
        return scores[userId];
    }

    public async Task<IReadOnlyDictionary<Guid, CourseScoreSummary>> GetStudentScoresAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, CourseScoreSummary>();
        }

        var passedRows = await db.StudentProgress.AsNoTracking()
            .Where(p => userIds.Contains(p.UserId) && p.IsPassed)
            .Select(p => new { p.UserId, p.AudioSourceId, p.ExerciseLevelId })
            .ToListAsync(ct);

        var adaptiveCounts = await db.TestSessions.AsNoTracking()
            .Where(s => userIds.Contains(s.UserId)
                        && s.Status == TestSessionStatus.Completed
                        && s.ExerciseLevel.ExerciseType == ExerciseType.AdaptiveEq)
            .GroupBy(s => s.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var passedByUser = passedRows
            .GroupBy(r => r.UserId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlySet<(Guid, Guid)>)g.Select(r => (r.AudioSourceId, r.ExerciseLevelId)).ToHashSet());

        var empty = new HashSet<(Guid, Guid)>();
        var result = new Dictionary<Guid, CourseScoreSummary>(userIds.Count);
        foreach (var userId in userIds)
        {
            var passed = passedByUser.TryGetValue(userId, out var set) ? set : empty;
            var adaptive = adaptiveCounts.GetValueOrDefault(userId);
            result[userId] = CourseScoringRules.Evaluate(passed, adaptive);
        }

        return result;
    }
}
