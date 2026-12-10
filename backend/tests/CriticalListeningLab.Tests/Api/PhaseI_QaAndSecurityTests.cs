using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Admin;
using CriticalListeningLab.Api.Features.TestSessions;
using CriticalListeningLab.Tests.Support;

namespace CriticalListeningLab.Tests.Api;

public class PhaseI_QaAndSecurityTests
{
    [Fact]
    public void Real_disk_pool_wav_files_have_valid_headers_and_aligned_stems()
    {
        var poolRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "CriticalListeningLab.Api", "wwwroot", "audio", "pool"));

        if (!Directory.Exists(poolRoot))
        {
            return; // Audio binaries are gitignored in clean CI checkouts
        }

        foreach (var file in new[] { "full-mix.wav", "drums.wav", "acoustic-guitar.wav", "vocal.wav" })
        {
            var path = Path.Combine(poolRoot, file);
            File.Exists(path).ShouldBeTrue($"Missing pool asset {path}");
            var info = ReadWavHeader(File.ReadAllBytes(path));
            info.SampleRate.ShouldBe(44100);
            info.FrameCount.ShouldBeGreaterThan(44100);
        }

        var stemFrameCounts = new List<int>();
        foreach (var role in RoughMixStemRoles.Ordered)
        {
            var path = Path.Combine(poolRoot, "stems", "song-01", $"{role}.wav");
            File.Exists(path).ShouldBeTrue($"Missing stem {path}");
            var info = ReadWavHeader(File.ReadAllBytes(path));
            info.SampleRate.ShouldBe(44100);
            stemFrameCounts.Add(info.FrameCount);
        }

        // All 4 stems must have identical sample count for zero-drift looping
        stemFrameCounts.Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task Cross_user_access_to_expanded_session_answer_and_lock_is_forbidden()
    {
        using var factory = new ApiFactory();
        using var owner = factory.CreateClient();
        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        (await owner.GetAsync("/api/me")).EnsureSuccessStatusCode();
        (await otherUser.GetAsync("/api/me")).EnsureSuccessStatusCode();
        await ProgressFixtures.DisableGuidedProgressionAsync(factory.Services);

        var levelId = SeedIds.Level("rough-mix", "mix", 1);
        var createRes = await owner.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("rough-mix", CatalogSeeder.MixedSourceSlug, levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var session = await createRes.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();

        (await otherUser.GetAsync($"/api/test-sessions/{session.SessionId}"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await otherUser.PostAsync($"/api/test-sessions/{session.SessionId}/questions/1/lock-reference", null))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await otherUser.PostAsJsonAsync(
            $"/api/test-sessions/{session.SessionId}/questions/1/answer",
            new { answer = new { gainsDb = new { drums = 0, guitar = 0, bass = 0, vocal = 0 } } }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Expanded_session_resumes_cleanly_enforces_order_and_handles_abandon()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await ProgressFixtures.DisableGuidedProgressionAsync(factory.Services);

        var levelId = SeedIds.Level("compression-match", "comp-match", 1);
        var start1 = await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("compression-match", CatalogSeeder.MixedSourceSlug, levelId));
        start1.StatusCode.ShouldBe(HttpStatusCode.Created);
        var session1 = await start1.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session1.ShouldNotBeNull();

        // Lock-reference on non-EX08 exercise -> 400 BadRequest
        (await client.PostAsync($"/api/test-sessions/{session1.SessionId}/questions/1/lock-reference", null))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Out-of-order answering (question 2 before question 1) -> 409 Conflict
        (await client.PostAsJsonAsync(
            $"/api/test-sessions/{session1.SessionId}/questions/2/answer",
            new { answer = new { releaseMs = 0, outputGainDb = 0 } }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Answer Q1 & Q2
        for (var i = 1; i <= 2; i++)
        {
            var ans = await client.PostAsJsonAsync(
                $"/api/test-sessions/{session1.SessionId}/questions/{i}/answer",
                new { answer = new { releaseMs = 0, outputGainDb = 3.5 } });
            ans.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Double-answering Q1 -> 409 Conflict
        (await client.PostAsJsonAsync(
            $"/api/test-sessions/{session1.SessionId}/questions/1/answer",
            new { answer = new { releaseMs = 100 } }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Reload via GET -> resumes cleanly at Q3 with clientDsp ready for instant Web Audio playback
        var resumed = await (await client.GetAsync($"/api/test-sessions/{session1.SessionId}")).Content
            .ReadFromJsonAsync<SessionView>(ApiJson.Options);
        resumed.ShouldNotBeNull();
        resumed!.SessionId.ShouldBe(session1.SessionId);
        resumed.AnsweredCount.ShouldBe(2);
        resumed.CurrentQuestion!.QuestionIndex.ShouldBe(3);
        resumed.CurrentQuestion.ClientDsp.ShouldNotBeNull();

        // Starting a new session while one is InProgress automatically abandons the old one
        var replaced = await (await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("compression-match", CatalogSeeder.MixedSourceSlug, levelId))).Content
            .ReadFromJsonAsync<SessionView>(ApiJson.Options);
        replaced!.SessionId.ShouldNotBe(session1.SessionId);
        replaced.CurrentQuestion!.QuestionIndex.ShouldBe(1);

        // Old session is now Abandoned -> answering it returns 409 Conflict
        (await client.PostAsJsonAsync(
            $"/api/test-sessions/{session1.SessionId}/questions/3/answer",
            new { answer = new { releaseMs = 0 } }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Explicitly abandoning the new session also returns 204 and blocks further answers
        (await client.PostAsync($"/api/test-sessions/{replaced.SessionId}/abandon", null))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PostAsJsonAsync(
            $"/api/test-sessions/{replaced.SessionId}/questions/1/answer",
            new { answer = new { releaseMs = 0 } }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Disabling_expanded_module_blocks_student_and_cohort_override_reenables_it()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        (await studentClient.GetAsync("/api/me")).EnsureSuccessStatusCode();
        await ProgressFixtures.DisableGuidedProgressionAsync(factory.Services);

        (await adminClient.PutAsJsonAsync("/api/admin/modules/eq-match", new UpdateModuleRequest(false)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await studentClient.GetAsync($"/api/modules/eq-match/sources/{CatalogSeeder.MixedSourceSlug}/tree"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await studentClient.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("eq-match", CatalogSeeder.MixedSourceSlug, SeedIds.Level("eq-match", "match", 1))))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await adminClient.PutAsJsonAsync("/api/admin/modules/eq-match", new UpdateModuleRequest(true)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var cohorts = await (await adminClient.GetAsync("/api/admin/cohorts")).Content
            .ReadFromJsonAsync<CohortListResponse>(ApiJson.Options);
        var activeCohort = cohorts!.Cohorts.Single(c => c.IsActive);

        (await adminClient.PutAsJsonAsync(
            $"/api/admin/cohorts/{activeCohort.Id}/modules/eq-match",
            new UpdateCohortModuleRequest(false)))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await studentClient.GetAsync($"/api/modules/eq-match/sources/{CatalogSeeder.MixedSourceSlug}/tree"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await adminClient.PutAsJsonAsync(
            $"/api/admin/cohorts/{activeCohort.Id}/modules/eq-match",
            new UpdateCohortModuleRequest(true)))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await studentClient.GetAsync($"/api/modules/eq-match/sources/{CatalogSeeder.MixedSourceSlug}/tree"))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Admin_total_assignable_levels_excludes_hidden_eq_intro_on_musical_sources()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        (await studentClient.GetAsync("/api/me")).EnsureSuccessStatusCode();

        var list = await (await adminClient.GetAsync("/api/admin/students")).Content
            .ReadFromJsonAsync<StudentListResponse>(ApiJson.Options);
        list.ShouldNotBeNull();
        list.Students[0].TotalLevelCount.ShouldBe(97);
    }

    private static (int SampleRate, int Channels, int FrameCount) ReadWavHeader(ReadOnlySpan<byte> bytes)
    {
        Encoding.ASCII.GetString(bytes[0..4]).ShouldBe("RIFF");
        Encoding.ASCII.GetString(bytes[8..12]).ShouldBe("WAVE");

        int sampleRate = 0, channels = 0, bitsPerSample = 0, dataBytes = 0;
        var offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes.Slice(offset, 4));
            var size = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 4, 4));
            offset += 8;
            if (id == "fmt " && size >= 16)
            {
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset + 2, 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 4, 4));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset + 14, 2));
            }
            else if (id == "data")
            {
                dataBytes = size;
            }

            offset += size + (size & 1);
        }

        var frameStride = channels * (bitsPerSample / 8);
        frameStride.ShouldBeGreaterThan(0);
        return (sampleRate, channels, dataBytes / frameStride);
    }
}
