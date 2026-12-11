using System.Net;
using System.Net.Http.Json;
using System.Text;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Features.Admin;
using CriticalListeningLab.Api.Features.Scoring;
using CriticalListeningLab.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CriticalListeningLab.Tests.Scoring;

public class CourseScoringTests
{
    [Fact]
    public void Scoring_rules_award_all_10_points_across_milestones_and_adaptive_eq()
    {
        var passed = new HashSet<(Guid, Guid)>();

        // 0 progress -> 0 / 10
        var empty = CourseScoringRules.Evaluate(passed, 0);
        empty.EarnedPoints.ShouldBe(0);
        empty.MaxPoints.ShouldBe(10);
        empty.Criteria.Count.ShouldBe(10);

        // 1. Osnove ekvalizacije (2 points)
        var pink = SeedIds.Source("eq", CatalogSeeder.StarterEqSourceSlug);
        passed.Add((pink, SeedIds.Level("eq", "boost", 2)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(1);
        passed.Add((pink, SeedIds.Level("eq", "boost", 3)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(2);

        // 2. Širina osnovnih vještina (2 points)
        passed.Add((pink, SeedIds.Level("eq", "cut", 1)));
        var cutOnly = CourseScoringRules.Evaluate(passed, 0);
        cutOnly.EarnedPoints.ShouldBe(2);
        cutOnly.Criteria.Single(c => c.Key == "eq-cut-and-music").ProgressHint.ShouldBe("1 / 2 uvjeta");

        passed.Add((SeedIds.Source("eq", "drums"), SeedIds.Level("eq", "boost", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(3);

        passed.Add((SeedIds.Source("stereo-pan", CatalogSeeder.MixedSourceSlug), SeedIds.Level("stereo-pan", "pan", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(4);

        // 3. Aktivni EQ, glasnoća i kašnjenje (2 points)
        var eqFreq = SeedIds.Source("eq-frequency", CatalogSeeder.MixedSourceSlug);
        var gainDiff = SeedIds.Source("gain-difference", CatalogSeeder.MixedSourceSlug);
        passed.Add((eqFreq, SeedIds.Level("eq-frequency", "boost", 2)));
        passed.Add((eqFreq, SeedIds.Level("eq-frequency", "cut", 1)));
        CourseScoringRules.Evaluate(passed, 0).Criteria.Single(c => c.Key == "active-eq-and-gain")
            .ProgressHint.ShouldBe("2 / 3 uvjeta");
        passed.Add((gainDiff, SeedIds.Level("gain-difference", "gain", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(5);

        passed.Add((SeedIds.Source("delay-time", CatalogSeeder.MixedSourceSlug), SeedIds.Level("delay-time", "delay", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(6);

        // 4. Kompresija (2 points)
        var compDrums = SeedIds.Source("compression", "drums");
        passed.Add((compDrums, SeedIds.Level("compression", "detection", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(6);
        passed.Add((compDrums, SeedIds.Level("compression", "detection", 2)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(7);

        passed.Add((
            SeedIds.Source("compression-match", CatalogSeeder.MixedSourceSlug),
            SeedIds.Level("compression-match", "comp-match", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(8);

        // 5. Završna sinteza — Grubi miks L1 (1 point)
        passed.Add((SeedIds.Source("rough-mix", CatalogSeeder.MixedSourceSlug), SeedIds.Level("rough-mix", "mix", 1)));
        CourseScoringRules.Evaluate(passed, 0).EarnedPoints.ShouldBe(9);

        // 6. Promjenjiva ekvalizacija (0.5 per completed session, capped at 1.0)
        CourseScoringRules.Evaluate(passed, 1).EarnedPoints.ShouldBe(9.5);
        CourseScoringRules.Evaluate(passed, 2).EarnedPoints.ShouldBe(10);
        CourseScoringRules.Evaluate(passed, 5).EarnedPoints.ShouldBe(10);
    }

    [Fact]
    public async Task Me_score_admin_students_progress_and_csv_export_return_consistent_points()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        (await studentClient.GetAsync("/api/me")).EnsureSuccessStatusCode();

        // Seed 2 passed milestones + 1 completed adaptive-eq session -> 2.5 / 10 points
        Guid studentId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var student = await db.Users.SingleAsync(u => u.Role == UserRole.Student);
            studentId = student.Id;

            var pink = SeedIds.Source("eq", CatalogSeeder.StarterEqSourceSlug);
            db.StudentProgress.AddRange(
                new StudentProgress
                {
                    Id = Guid.CreateVersion7(),
                    UserId = studentId,
                    AudioSourceId = pink,
                    ExerciseLevelId = SeedIds.Level("eq", "boost", 2),
                    BestScore = 15,
                    AttemptCount = 1,
                    IsPassed = true,
                    FirstPassedAt = DateTimeOffset.UtcNow
                },
                new StudentProgress
                {
                    Id = Guid.CreateVersion7(),
                    UserId = studentId,
                    AudioSourceId = pink,
                    ExerciseLevelId = SeedIds.Level("eq", "boost", 3),
                    BestScore = 15,
                    AttemptCount = 1,
                    IsPassed = true,
                    FirstPassedAt = DateTimeOffset.UtcNow
                });

            db.TestSessions.Add(new TestSession
            {
                Id = Guid.CreateVersion7(),
                UserId = studentId,
                AudioSourceId = SeedIds.Source("adaptive-eq", CatalogSeeder.MixedSourceSlug),
                ExerciseLevelId = SeedIds.Level("adaptive-eq", "boost", 1),
                Status = TestSessionStatus.Completed,
                QuestionCount = 40,
                PassThreshold = 1,
                CorrectAnswers = 25,
                Passed = true,
                StartedAt = DateTimeOffset.UtcNow,
                CompletedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        // 1. Student GET /api/me/score
        var meScore = await studentClient.GetFromJsonAsync<CourseScoreSummary>("/api/me/score", ApiJson.Options);
        meScore.ShouldNotBeNull();
        meScore!.EarnedPoints.ShouldBe(2.5);
        meScore.MaxPoints.ShouldBe(10);

        // 2. Admin GET /api/admin/students
        var list = await adminClient.GetFromJsonAsync<StudentListResponse>("/api/admin/students", ApiJson.Options);
        list.ShouldNotBeNull();
        list!.Students[0].EarnedPoints.ShouldBe(2.5);
        list.Students[0].MaxPoints.ShouldBe(10);

        // 3. Admin GET /api/admin/students/{id}/progress
        var progress = await adminClient.GetFromJsonAsync<StudentProgressResponse>(
            $"/api/admin/students/{studentId}/progress", ApiJson.Options);
        progress.ShouldNotBeNull();
        progress!.Score.ShouldNotBeNull();
        progress.Score!.EarnedPoints.ShouldBe(2.5);

        // 4. Admin GET /api/admin/students/export -> UTF-8 BOM CSV with 2,5
        var csvRes = await adminClient.GetAsync("/api/admin/students/export");
        csvRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        csvRes.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        var bytes = await csvRes.Content.ReadAsByteArrayAsync();
        bytes[0].ShouldBe((byte)0xEF);
        bytes[1].ShouldBe((byte)0xBB);
        bytes[2].ShouldBe((byte)0xBF);
        var csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        csv.ShouldContain("Osvojeni bodovi;Maksimalno bodova");
        csv.ShouldContain(";2,5;10;");
    }
}
