using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Me;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.TestSessions;
using CriticalListeningLab.Tests.Api;
using CriticalListeningLab.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CriticalListeningLab.Tests.Questions;

public class AdaptiveEqLeaderboardTests
{
    [Fact]
    public async Task Leaderboard_enforces_top5_one_per_student_reliable_only_tiebreakers_personal_row_and_opt_out()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await ProgressFixtures.DisableGuidedProgressionAsync(factory.Services);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/me", ApiJson.Options);
        me.ShouldNotBeNull();
        me!.ShowOnLeaderboard.ShouldBeTrue();

        var baseTime = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        Guid currentUserId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var activeCohortId = SeedIds.Cohort(CatalogSeeder.CohortName);
            var otherCohort = new Cohort
            {
                Id = Guid.CreateVersion7(),
                Name = "2024/25",
                IsActive = false,
                CreatedAt = baseTime
            };
            db.Cohorts.Add(otherCohort);

            var currentStudent = await db.Users.SingleAsync(u => u.Role == UserRole.Student);
            currentUserId = currentStudent.Id;

            // Create 6 other students in active cohort + 1 in another cohort
            var s1 = AddStudent(db, "Ana Anić", activeCohortId);
            var s2 = AddStudent(db, "Bruno Babić", activeCohortId);
            var s3 = AddStudent(db, "Cecilija Curić", activeCohortId);
            var s4 = AddStudent(db, "David Dukić", activeCohortId);
            var s5 = AddStudent(db, "Elena Ević", activeCohortId);
            var sCeiling = AddStudent(db, "Filip Ferić", activeCohortId);
            var sOtherCohort = AddStudent(db, "Goran Galić", otherCohort.Id);

            // s1: 2 sessions -> only best (0.5 dB floor, 40/40) counts!
            SeedAdaptiveSession(db, s1.Id, "boost", targetFloorOrStopDb: 4.0, baseTime.AddHours(1));
            SeedAdaptiveSession(db, s1.Id, "boost", targetFloorOrStopDb: 0.5, baseTime.AddHours(2), overrideCorrectCount: 40);

            // s2: exact same 0.5 dB threshold as s1, but 39/40 -> loses tie-breaker to s1 (higher correct)
            SeedAdaptiveSession(db, s2.Id, "boost", targetFloorOrStopDb: 0.5, baseTime.AddHours(1), overrideCorrectCount: 39);

            // s3 & s4: exact same 2.0 dB threshold AND same correct answers -> s3 earlier CompletedAt wins tie-breaker
            SeedAdaptiveSession(db, s4.Id, "boost", targetFloorOrStopDb: 2.0, baseTime.AddHours(5), overrideCorrectCount: 30);
            SeedAdaptiveSession(db, s3.Id, "boost", targetFloorOrStopDb: 2.0, baseTime.AddHours(3), overrideCorrectCount: 30);

            // s5: 3.0 dB -> rank #5
            SeedAdaptiveSession(db, s5.Id, "boost", targetFloorOrStopDb: 3.0, baseTime.AddHours(4));

            // currentStudent: 5.0 dB -> rank #6 (outside Top 5!)
            SeedAdaptiveSession(db, currentUserId, "boost", targetFloorOrStopDb: 5.0, baseTime.AddHours(6));

            // sCeiling: unreliable ceiling session (all wrong at 12 dB) + unfinished session -> MUST be excluded
            SeedAdaptiveSession(db, sCeiling.Id, "boost", targetFloorOrStopDb: null, baseTime.AddHours(1));
            SeedAdaptiveSession(db, sCeiling.Id, "boost", targetFloorOrStopDb: 0.5, baseTime.AddHours(2), status: TestSessionStatus.InProgress);

            // sOtherCohort: 0.5 dB in different cohort -> MUST be excluded from active cohort leaderboard
            SeedAdaptiveSession(db, sOtherCohort.Id, "boost", targetFloorOrStopDb: 0.5, baseTime);

            await db.SaveChangesAsync();
        }

        // 1. Verify Top 5, tie-breakers, reliable filter, cohort isolation, and current user #6 standing
        var board = await client.GetFromJsonAsync<AdaptiveEqLeaderboardResponse>(
            "/api/modules/adaptive-eq/leaderboard", ApiJson.Options);
        board.ShouldNotBeNull();
        board!.CohortName.ShouldBe(CatalogSeeder.CohortName);
        board.CurrentUserOptedIn.ShouldBeTrue();

        var boost = board.Categories.Single(c => c.SegmentKey == "boost");
        boost.TotalRankedStudents.ShouldBe(6);
        boost.TopEntries.Count.ShouldBe(5);
        boost.TopEntries.Select(e => e.DisplayName).ShouldBe(
        [
            "Ana Anić",        // #1: 0.5 dB, 40/40
            "Bruno Babić",     // #2: 0.5 dB, 39/40
            "Cecilija Curić",  // #3: ~2.0 dB, 30/40, earlier
            "David Dukić",     // #4: ~2.0 dB, 30/40, later
            "Elena Ević"       // #5: ~3.0 dB
        ]);
        boost.TopEntries.Select(e => e.Rank).ShouldBe([1, 2, 3, 4, 5]);
        boost.TopEntries.ShouldAllBe(e => !e.IsCurrentUser);

        boost.CurrentUser.ShouldNotBeNull();
        boost.CurrentUser!.Rank.ShouldBe(6);
        boost.CurrentUser.IsInTop5.ShouldBeFalse();
        boost.CurrentUser.IsHiddenByOptOut.ShouldBeFalse();

        // 2. Current user opts out via PUT /api/me/leaderboard-visibility -> hidden from public count, keeps personal result
        var optOutRes = await client.PutAsJsonAsync(
            "/api/me/leaderboard-visibility",
            new UpdateLeaderboardVisibilityRequest(false));
        optOutRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await optOutRes.Content.ReadFromJsonAsync<LeaderboardVisibilityResponse>(ApiJson.Options))!
            .ShowOnLeaderboard.ShouldBeFalse();

        var afterOptOut = await client.GetFromJsonAsync<AdaptiveEqLeaderboardResponse>(
            "/api/modules/adaptive-eq/leaderboard", ApiJson.Options);
        afterOptOut!.CurrentUserOptedIn.ShouldBeFalse();
        var boostOptOut = afterOptOut.Categories.Single(c => c.SegmentKey == "boost");
        boostOptOut.TotalRankedStudents.ShouldBe(5);
        boostOptOut.CurrentUser.ShouldNotBeNull();
        boostOptOut.CurrentUser!.Rank.ShouldBeNull();
        boostOptOut.CurrentUser.IsHiddenByOptOut.ShouldBeTrue();

        // 3. Re-opt-in AND improve current student to beat rank #5 -> appears inside Top 5 with IsCurrentUser=true
        (await client.PutAsJsonAsync(
            "/api/me/leaderboard-visibility",
            new UpdateLeaderboardVisibilityRequest(true))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            SeedAdaptiveSession(db, currentUserId, "boost", targetFloorOrStopDb: 1.0, baseTime.AddHours(7));
            await db.SaveChangesAsync();
        }

        var afterImprove = await client.GetFromJsonAsync<AdaptiveEqLeaderboardResponse>(
            "/api/modules/adaptive-eq/leaderboard", ApiJson.Options);
        var boostImproved = afterImprove!.Categories.Single(c => c.SegmentKey == "boost");
        boostImproved.TopEntries.Count.ShouldBe(5);
        boostImproved.TopEntries.ShouldContain(e => e.IsCurrentUser && e.Rank == 3);
        boostImproved.CurrentUser!.Rank.ShouldBe(3);
        boostImproved.CurrentUser.IsInTop5.ShouldBeTrue();
    }

    private static User AddStudent(AppDbContext db, string displayName, Guid cohortId)
    {
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            EntraObjectId = Guid.NewGuid().ToString(),
            Email = $"{Guid.NewGuid():N}@student.algebra.hr",
            DisplayName = displayName,
            Role = UserRole.Student,
            CohortId = cohortId,
            ShowOnLeaderboard = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        return user;
    }

    private static void SeedAdaptiveSession(
        AppDbContext db,
        Guid userId,
        string segmentKey,
        double? targetFloorOrStopDb,
        DateTimeOffset completedAt,
        int? overrideCorrectCount = null,
        TestSessionStatus status = TestSessionStatus.Completed)
    {
        var levelId = SeedIds.Level("adaptive-eq", segmentKey, 1);
        var sourceId = SeedIds.Source("adaptive-eq", CatalogSeeder.MixedSourceSlug);
        var config = new AdaptiveEqConfig(
            segmentKey,
            [125, 250, 500, 1000, 2000, 4000, 8000],
            AdaptiveEqStaircase.DefaultLadderDb,
            1.0);
        var sessionId = Guid.CreateVersion7();

        var answered = new List<AdaptiveEqAnsweredTrial>();
        var questions = new List<TestSessionQuestion>();
        var correctCount = 0;

        for (var i = 1; i <= 40; i++)
        {
            var state = AdaptiveEqStaircase.EvaluateProgress(config, answered);
            var mag = state.CurrentMagnitudeDb;

            bool isCorrect;
            if (targetFloorOrStopDb is null)
            {
                // Ceiling: all wrong at 12 dB
                isCorrect = false;
            }
            else if (targetFloorOrStopDb <= 0.5)
            {
                // Floor: all correct at 0.5 dB
                isCorrect = true;
            }
            else
            {
                isCorrect = mag > targetFloorOrStopDb.Value;
            }

            if (isCorrect) correctCount++;
            answered.Add(new AdaptiveEqAnsweredTrial(i, 1000, mag, isCorrect));

            var promptJson = JsonSerializer.Serialize(
                new QuestionPromptJson(
                    "Koja je frekvencija promijenjena?",
                    [],
                    new EqBandPrompt(1000, mag, 1.0)),
                ExerciseConfig.JsonOptions);

            questions.Add(new TestSessionQuestion
            {
                Id = Guid.CreateVersion7(),
                TestSessionId = sessionId,
                QuestionIndex = i,
                PromptJson = promptJson,
                CorrectAnswerKey = "1000",
                StudentAnswerKey = isCorrect ? "1000" : "500",
                IsCorrect = isCorrect,
                AnsweredAt = completedAt,
                AudioToken = Guid.NewGuid()
            });
        }

        db.TestSessions.Add(new TestSession
        {
            Id = sessionId,
            UserId = userId,
            AudioSourceId = sourceId,
            ExerciseLevelId = levelId,
            Status = status,
            QuestionCount = 40,
            PassThreshold = 1,
            CorrectAnswers = overrideCorrectCount ?? correctCount,
            Passed = status == TestSessionStatus.Completed,
            StartedAt = completedAt.AddMinutes(-5),
            CompletedAt = status == TestSessionStatus.Completed ? completedAt : null,
            Questions = questions
        });
    }
}
