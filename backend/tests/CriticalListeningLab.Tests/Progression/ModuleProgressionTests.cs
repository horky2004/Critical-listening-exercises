using System.Net;
using System.Net.Http.Json;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Features.Admin;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.Progress;
using CriticalListeningLab.Api.Features.TestSessions;
using CriticalListeningLab.Tests.Api;
using CriticalListeningLab.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CriticalListeningLab.Tests.Progression;

public class ModuleProgressionTests
{
    [Fact]
    public async Task Guided_progression_unlocks_modules_across_all_phases_in_order()
    {
        await using var db = await TestDb.CreateSeededInMemoryAsync();
        var student = await AddStudentAsync(db, assignCohort: true);
        var progression = new ProgressionService(db, TimeProvider.System);
        var access = new ModuleAccessService(db);

        // Phase 0: only eq & compression (teacher-controlled) are available initially
        var initial = await access.GetAllModuleAvailabilitiesAsync(student.Id, CancellationToken.None);
        initial["eq"].IsAvailable.ShouldBeTrue();
        initial["compression"].IsAvailable.ShouldBeTrue();

        foreach (var slug in new[]
                 {
                     "gain-difference", "stereo-pan", "adaptive-eq",
                     "eq-frequency", "delay-time", "eq-match", "compression-match", "rough-mix"
                 })
        {
            initial[slug].IsAvailable.ShouldBeFalse();
            initial[slug].UnavailableReason.ShouldBe("PrerequisitesNotMet");
            initial[slug].Prerequisites.ShouldNotBeEmpty();
            initial[slug].Prerequisites.ShouldAllBe(p => !p.IsMet);
        }

        // Complete EQ pink-noise intro + Boost +12 dB (L2) -> partial progress (1/2) on Phase 1 modules
        var pink = SeedIds.Source("eq", CatalogSeeder.StarterEqSourceSlug);
        await ProgressFixtures.CompleteFrequencyIntroAsync(progression, student.Id);
        await progression.ApplyTestResultAsync(
            student.Id, pink, SeedIds.Level("eq", "boost", 2), CatalogSeeder.PassThreshold, CancellationToken.None);

        var afterBoost2 = await access.GetAllModuleAvailabilitiesAsync(student.Id, CancellationToken.None);
        afterBoost2["gain-difference"].IsAvailable.ShouldBeFalse();
        afterBoost2["gain-difference"].Prerequisites.Count(p => p.IsMet).ShouldBe(1);
        afterBoost2["gain-difference"].Prerequisites.Count.ShouldBe(2);

        // Pass Boost +9 dB (L3) on pink-noise -> unlocks Phase 1 (gain-difference, stereo-pan, adaptive-eq)
        await progression.ApplyTestResultAsync(
            student.Id, pink, SeedIds.Level("eq", "boost", 3), CatalogSeeder.PassThreshold, CancellationToken.None);

        var afterPhase1 = await access.GetAllModuleAvailabilitiesAsync(student.Id, CancellationToken.None);
        afterPhase1["gain-difference"].IsAvailable.ShouldBeTrue();
        afterPhase1["stereo-pan"].IsAvailable.ShouldBeTrue();
        afterPhase1["adaptive-eq"].IsAvailable.ShouldBeTrue();
        afterPhase1["eq-frequency"].IsAvailable.ShouldBeFalse();
        afterPhase1["delay-time"].IsAvailable.ShouldBeFalse();

        // Phase 2A: eq-frequency needs Cut -12 dB + 1 classic level on a musical EQ source
        await progression.ApplyTestResultAsync(
            student.Id, pink, SeedIds.Level("eq", "cut", 1), CatalogSeeder.PassThreshold, CancellationToken.None);
        (await access.GetModuleAvailabilityAsync(student.Id, "eq-frequency", CancellationToken.None))
            .IsAvailable.ShouldBeFalse();

        await progression.ApplyTestResultAsync(
            student.Id,
            SeedIds.Source("eq", "drums"),
            SeedIds.Level("eq", "boost", 1),
            CatalogSeeder.PassThreshold,
            CancellationToken.None);
        (await access.GetModuleAvailabilityAsync(student.Id, "eq-frequency", CancellationToken.None))
            .IsAvailable.ShouldBeTrue();

        // Phase 2B: delay-time needs stereo-pan L1
        await progression.ApplyTestResultAsync(
            student.Id,
            SeedIds.Source("stereo-pan", CatalogSeeder.MixedSourceSlug),
            SeedIds.Level("stereo-pan", "pan", 1),
            8,
            CancellationToken.None,
            passThreshold: 8);
        (await access.GetModuleAvailabilityAsync(student.Id, "delay-time", CancellationToken.None))
            .IsAvailable.ShouldBeTrue();

        // Phase 3: eq-match needs eq-frequency boost L2, eq-frequency cut L1, and gain-difference L1
        var eqFreqSource = SeedIds.Source("eq-frequency", CatalogSeeder.MixedSourceSlug);
        var gainSource = SeedIds.Source("gain-difference", CatalogSeeder.MixedSourceSlug);
        await progression.ApplyTestResultAsync(
            student.Id, eqFreqSource, SeedIds.Level("eq-frequency", "boost", 1), 8, CancellationToken.None, 8);
        await progression.ApplyTestResultAsync(
            student.Id, eqFreqSource, SeedIds.Level("eq-frequency", "boost", 2), 8, CancellationToken.None, 8);
        await progression.ApplyTestResultAsync(
            student.Id, eqFreqSource, SeedIds.Level("eq-frequency", "cut", 1), 8, CancellationToken.None, 8);
        (await access.GetModuleAvailabilityAsync(student.Id, "eq-match", CancellationToken.None))
            .IsAvailable.ShouldBeFalse();

        await progression.ApplyTestResultAsync(
            student.Id, gainSource, SeedIds.Level("gain-difference", "gain", 1), 8, CancellationToken.None, 8);
        (await access.GetModuleAvailabilityAsync(student.Id, "eq-match", CancellationToken.None))
            .IsAvailable.ShouldBeTrue();

        // Phase 4: rough-mix needs gain-difference L2 AND eq-match L1
        await progression.ApplyTestResultAsync(
            student.Id, gainSource, SeedIds.Level("gain-difference", "gain", 2), 8, CancellationToken.None, 8);
        (await access.GetModuleAvailabilityAsync(student.Id, "rough-mix", CancellationToken.None))
            .IsAvailable.ShouldBeFalse();

        await progression.ApplyTestResultAsync(
            student.Id,
            SeedIds.Source("eq-match", CatalogSeeder.MixedSourceSlug),
            SeedIds.Level("eq-match", "match", 1),
            8,
            CancellationToken.None,
            8);
        (await access.GetModuleAvailabilityAsync(student.Id, "rough-mix", CancellationToken.None))
            .IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public async Task Compression_is_manual_and_compression_match_follows_compression_plus_level2_prerequisite()
    {
        await using var db = await TestDb.CreateSeededInMemoryAsync();
        var student = await AddStudentAsync(db, assignCohort: true);
        var cohortId = student.CohortId!.Value;
        var progression = new ProgressionService(db, TimeProvider.System);
        var access = new ModuleAccessService(db);

        // Teacher turns off Compression for cohort -> BOTH compression and compression-match are teacher-disabled
        var cohortOverride = new CohortModuleAvailability
        {
            Id = Guid.CreateVersion7(),
            CohortId = cohortId,
            ModuleId = SeedIds.Module("compression"),
            IsEnabled = false
        };
        db.CohortModuleAvailabilities.Add(cohortOverride);
        await db.SaveChangesAsync();

        var whenOff = await access.GetAllModuleAvailabilitiesAsync(student.Id, CancellationToken.None);
        whenOff["compression"].IsAvailable.ShouldBeFalse();
        whenOff["compression"].UnavailableReason.ShouldBe("NotEnabledForCohort");
        whenOff["compression-match"].IsAvailable.ShouldBeFalse();
        whenOff["compression-match"].UnavailableReason.ShouldBe("NotEnabledForCohort");

        // Even if cohort switches to Free Access, teacher disable on compression STILL hides both
        db.Cohorts.Single(c => c.Id == cohortId).GuidedProgressionEnabled = false;
        await db.SaveChangesAsync();
        (await access.GetModuleAvailabilityAsync(student.Id, "compression", CancellationToken.None))
            .UnavailableReason.ShouldBe("NotEnabledForCohort");
        (await access.GetModuleAvailabilityAsync(student.Id, "compression-match", CancellationToken.None))
            .UnavailableReason.ShouldBe("NotEnabledForCohort");

        // Restore guided progression + teacher turns ON compression -> compression available, compression-match needs L2
        db.Cohorts.Single(c => c.Id == cohortId).GuidedProgressionEnabled = true;
        cohortOverride.IsEnabled = true;
        await db.SaveChangesAsync();

        var whenOn = await access.GetAllModuleAvailabilitiesAsync(student.Id, CancellationToken.None);
        whenOn["compression"].IsAvailable.ShouldBeTrue();
        whenOn["compression-match"].IsAvailable.ShouldBeFalse();
        whenOn["compression-match"].UnavailableReason.ShouldBe("PrerequisitesNotMet");

        // Passing compression L1 is not enough; passing L2 unlocks compression-match
        var compDrums = SeedIds.Source("compression", "drums");
        await progression.ApplyTestResultAsync(
            student.Id, compDrums, SeedIds.Level("compression", "detection", 1), CatalogSeeder.PassThreshold, CancellationToken.None);
        (await access.GetModuleAvailabilityAsync(student.Id, "compression-match", CancellationToken.None))
            .IsAvailable.ShouldBeFalse();

        await progression.ApplyTestResultAsync(
            student.Id, compDrums, SeedIds.Level("compression", "detection", 2), CatalogSeeder.PassThreshold, CancellationToken.None);
        (await access.GetModuleAvailabilityAsync(student.Id, "compression-match", CancellationToken.None))
            .IsAvailable.ShouldBeTrue();

        // If teacher globally disables compression later, compression-match is globally unavailable too
        db.Modules.Single(m => m.Slug == "compression").IsEnabledGlobally = false;
        await db.SaveChangesAsync();
        (await access.GetModuleAvailabilityAsync(student.Id, "compression-match", CancellationToken.None))
            .UnavailableReason.ShouldBe("NotEnabledGlobally");
    }

    [Fact]
    public async Task Admin_bypasses_student_progression_and_cohort_toggle_controls_student_access()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        // Admin sees all modules available
        var adminModules = await adminClient.GetFromJsonAsync<ModuleListResponse>("/api/modules", ApiJson.Options);
        adminModules.ShouldNotBeNull();
        adminModules.Modules.ShouldAllBe(m => m.IsAvailable);

        // Fresh student sees locked expanded modules with PrerequisitesNotMet
        var studentModules = await studentClient.GetFromJsonAsync<ModuleListResponse>("/api/modules", ApiJson.Options);
        studentModules.ShouldNotBeNull();
        studentModules.Modules.Single(m => m.Slug == "eq").IsAvailable.ShouldBeTrue();
        var stereoPan = studentModules.Modules.Single(m => m.Slug == "stereo-pan");
        stereoPan.IsAvailable.ShouldBeFalse();
        stereoPan.UnavailableReason.ShouldBe("PrerequisitesNotMet");
        stereoPan.Prerequisites.ShouldNotBeNull();
        stereoPan.Prerequisites!.Count.ShouldBe(2);

        // Admin switches active cohort to Free Access (GuidedProgressionEnabled = false)
        var cohorts = await adminClient.GetFromJsonAsync<CohortListResponse>("/api/admin/cohorts", ApiJson.Options);
        var active = cohorts!.Cohorts.Single(c => c.IsActive);
        active.GuidedProgressionEnabled.ShouldBeTrue();

        var updateRes = await adminClient.PutAsJsonAsync(
            $"/api/admin/cohorts/{active.Id}",
            new UpdateCohortRequest(active.Name, active.IsActive, GuidedProgressionEnabled: false));
        updateRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updatedCohort = await updateRes.Content.ReadFromJsonAsync<AdminCohortItem>(ApiJson.Options);
        updatedCohort!.GuidedProgressionEnabled.ShouldBeFalse();

        // Student now has access to all teacher-enabled modules
        var unlockedModules = await studentClient.GetFromJsonAsync<ModuleListResponse>("/api/modules", ApiJson.Options);
        unlockedModules!.Modules.ShouldAllBe(m => m.IsAvailable);
    }

    [Fact]
    public async Task Completing_prerequisite_session_reports_newly_unlocked_modules_in_result()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        (await client.GetAsync("/api/me")).EnsureSuccessStatusCode();

        // Pre-pass compression L1 so we can play compression L2 right away
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var student = await db.Users.SingleAsync(u => u.Role == UserRole.Student);
            var progression = scope.ServiceProvider.GetRequiredService<IProgressionService>();
            await progression.ApplyTestResultAsync(
                student.Id,
                SeedIds.Source("compression", "drums"),
                SeedIds.Level("compression", "detection", 1),
                CatalogSeeder.PassThreshold,
                CancellationToken.None);
        }

        // Start & pass compression L2 -> should report compression-match in NewlyUnlockedModules
        var levelId = SeedIds.Level("compression", "detection", 2);
        var createRes = await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("compression", "drums", levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var session = await createRes.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();

        List<string> correctKeys;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            correctKeys = await db.TestSessionQuestions
                .Where(q => q.TestSessionId == session.SessionId)
                .OrderBy(q => q.QuestionIndex)
                .Select(q => q.CorrectAnswerKey)
                .ToListAsync();
        }

        AnswerView? last = null;
        for (var i = 0; i < correctKeys.Count; i++)
        {
            var res = await client.PostAsJsonAsync(
                $"/api/test-sessions/{session.SessionId}/questions/{i + 1}/answer",
                new { answerKey = correctKeys[i] });
            res.StatusCode.ShouldBe(HttpStatusCode.OK);
            last = await res.Content.ReadFromJsonAsync<AnswerView>(ApiJson.Options);
        }

        last.ShouldNotBeNull();
        last!.Result.ShouldNotBeNull();
        last.Result!.Passed.ShouldBeTrue();
        last.Result.NewlyUnlockedModules.ShouldNotBeNull();
        last.Result.NewlyUnlockedModules!.Select(m => m.Slug).ShouldBe(["compression-match"]);
    }

    private static async Task<User> AddStudentAsync(AppDbContext db, bool assignCohort = false)
    {
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            EntraObjectId = Guid.NewGuid().ToString(),
            Email = $"{Guid.NewGuid():N}@student.algebra.hr",
            DisplayName = "Student",
            Role = UserRole.Student,
            CohortId = assignCohort ? SeedIds.Cohort(CatalogSeeder.CohortName) : null,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}
