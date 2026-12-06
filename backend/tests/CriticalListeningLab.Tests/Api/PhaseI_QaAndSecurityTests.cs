using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Admin;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Tests.Api;

public class PhaseI_QaAndSecurityTests
{
    [Fact]
    public void Headroom_audit_all_eight_dsp_processors_stay_clean_at_worst_case_levels()
    {
        // Realistic studio master peak at -8 dBFS (~0.398 linear)
        var synth = WavCodec.Decode(
            WavCodec.GenerateSyntheticWav(44100, 0.5, [120.0, 440.0, 1000.0, 3500.0], peakAmplitude: 0.39f, pulsed: true));

        // EX01: +12 dB peaking boost with symmetric -6 dB reference pad
        var ex01 = DspProcessors.ApplyEqBands(
            synth,
            [new EqFilterSpec(EqFilterTypes.Peaking, 1000, 12.0, 1.4)],
            DspProcessors.EqReferencePadDb);
        AssertNoClippingOrNaN(ex01, "EX01 +12 dB boost");

        // EX02: -12 dB peaking cut with symmetric -6 dB reference pad
        var ex02 = DspProcessors.ApplyEqBands(
            synth,
            [new EqFilterSpec(EqFilterTypes.Peaking, 1000, -12.0, 1.4)],
            DspProcessors.EqReferencePadDb);
        AssertNoClippingOrNaN(ex02, "EX02 -12 dB cut");

        // EX03: hard pan L & R
        AssertNoClippingOrNaN(DspProcessors.ApplyStereoPan(synth, -100), "EX03 hard left");
        AssertNoClippingOrNaN(DspProcessors.ApplyStereoPan(synth, +100), "EX03 hard right");

        // EX04: +12 dB gain with -12 dB reference pad
        var ex04 = DspProcessors.ApplyGainDifference(synth, +12.0, DspProcessors.GainDifferenceReferencePadDb);
        AssertNoClippingOrNaN(ex04, "EX04 +12 dB gain");

        // EX05: 3-band EQ match with symmetric -6 dB reference pad
        var ex05 = DspProcessors.ApplyEqBands(
            synth,
            [
                new EqFilterSpec(EqFilterTypes.LowShelf, 150, 6.0, 0.707),
                new EqFilterSpec(EqFilterTypes.Peaking, 1200, 9.0, 1.5),
                new EqFilterSpec(EqFilterTypes.HighShelf, 6000, 6.0, 0.707)
            ],
            DspProcessors.EqReferencePadDb);
        AssertNoClippingOrNaN(ex05, "EX05 3-band EQ");

        // EX06: delay with wet mix & low-pass
        var ex06 = DspProcessors.ApplyDelay(synth, 150, feedback: 0.0, wetMix: 0.4, lowPassHz: 5000);
        AssertNoClippingOrNaN(ex06, "EX06 delay");

        // EX07: compressor with 0 ms floor
        var ex07 = DspProcessors.ApplyCompressor(synth, ratio: 8.0, attackMs: 0, releaseMs: 0, thresholdDb: -18.0, kneeDb: 3.0);
        AssertNoClippingOrNaN(ex07, "EX07 compressor 0ms");

        // EX08: 4 stems ALL pushed to worst-case +6 dB summed with -12 dB headroom
        var ex08 = DspProcessors.MixStems(
            [(synth, 6.0), (synth, 6.0), (synth, 6.0), (synth, 6.0)],
            DspProcessors.RoughMixSummingHeadroomDb);
        AssertNoClippingOrNaN(ex08, "EX08 4 stems at +6 dB");
    }

    [Fact]
    public void Real_disk_pool_wav_files_decode_cleanly_and_have_aligned_stems_without_clipping()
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
            var pcm = WavCodec.Decode(File.ReadAllBytes(path));
            pcm.SampleRate.ShouldBe(44100);
            pcm.FrameCount.ShouldBeGreaterThan(44100);

            // Worst-case +12 dB boost with EqReferencePadDb & +12 dB gain with GainDifferenceReferencePadDb
            AssertNoClippingOrNaN(
                DspProcessors.ApplyEqBands(pcm, [new EqFilterSpec(EqFilterTypes.Peaking, 1000, 12.0, 1.4)], DspProcessors.EqReferencePadDb),
                $"{file} EX01 +12dB");
            AssertNoClippingOrNaN(
                DspProcessors.ApplyGainDifference(pcm, 12.0, DspProcessors.GainDifferenceReferencePadDb),
                $"{file} EX04 +12dB");
        }

        var stemBuffers = new List<(StereoPcmBuffer Buffer, double GainDb)>();
        foreach (var role in RoughMixStemRoles.Ordered)
        {
            var path = Path.Combine(poolRoot, "stems", "song-01", $"{role}.wav");
            File.Exists(path).ShouldBeTrue($"Missing stem {path}");
            var pcm = WavCodec.Decode(File.ReadAllBytes(path));
            pcm.SampleRate.ShouldBe(44100);
            stemBuffers.Add((pcm, 6.0));
        }

        // All 4 stems must have identical sample count for zero-drift looping
        stemBuffers.Select(s => s.Buffer.FrameCount).Distinct().Count().ShouldBe(1);
        AssertNoClippingOrNaN(DspProcessors.MixStems(stemBuffers, DspProcessors.RoughMixSummingHeadroomDb), "song-01 all +6 dB");
    }

    [Fact]
    public async Task Cross_user_access_to_expanded_session_audio_answer_and_lock_is_forbidden()
    {
        using var factory = new ApiFactory();
        using var owner = factory.CreateClient();
        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        // Provision both users
        (await owner.GetAsync("/api/me")).EnsureSuccessStatusCode();
        (await otherUser.GetAsync("/api/me")).EnsureSuccessStatusCode();

        // Owner starts EX08 session
        var levelId = SeedIds.Level("rough-mix", "mix", 1);
        var createRes = await owner.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("rough-mix", CatalogSeeder.MixedSourceSlug, levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var session = await createRes.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();

        // Another user cannot view session, fetch audio token, lock reference, or submit answer
        (await otherUser.GetAsync($"/api/test-sessions/{session.SessionId}"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var tokenRes = await otherUser.GetAsync(session.CurrentQuestion!.Audio.Url);
        tokenRes.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await tokenRes.Content.ReadAsStringAsync()).ShouldContain("session-not-owned");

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

        // Reload via GET -> resumes at Q3 with same sessionId & no target leakage
        var resumedRaw = await (await client.GetAsync($"/api/test-sessions/{session1.SessionId}")).Content.ReadAsStringAsync();
        resumedRaw.ShouldNotContain("targetJson", Case.Insensitive);
        var resumed = JsonSerializer.Deserialize<SessionView>(resumedRaw, ApiJson.Options)!;
        resumed.SessionId.ShouldBe(session1.SessionId);
        resumed.AnsweredCount.ShouldBe(2);
        resumed.CurrentQuestion!.QuestionIndex.ShouldBe(3);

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

        // Disable eq-match globally
        (await adminClient.PutAsJsonAsync("/api/admin/modules/eq-match", new UpdateModuleRequest(false)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        // Student is blocked from tree and starting sessions
        var treeBlocked = await studentClient.GetAsync($"/api/modules/eq-match/sources/{CatalogSeeder.MixedSourceSlug}/tree");
        treeBlocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var startBlocked = await studentClient.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("eq-match", CatalogSeeder.MixedSourceSlug, SeedIds.Level("eq-match", "match", 1)));
        startBlocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Re-enable globally, then disable specifically for the active cohort via cohort override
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

        // Re-enable for the active cohort -> student regains access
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
        // EQ: 16 (pink-noise incl. 3 intro) + 13*3 (drums/guitar/vocal classic only) = 55
        // Compression: 3*2 = 6
        // Expanded 7 modules: 8 + 4 + 4 + 6 + 4 + 4 + 3 = 33
        // Total = 55 + 6 + 33 = 94 (previously overcounted by 9 hidden intro rows = 103)
        list.Students[0].TotalLevelCount.ShouldBe(94);
    }

    private static void AssertNoClippingOrNaN(StereoPcmBuffer buffer, string label)
    {
        float maxAbs = 0;
        for (var i = 0; i < buffer.FrameCount; i++)
        {
            var l = buffer.Left[i];
            var r = buffer.Right[i];
            float.IsFinite(l).ShouldBeTrue($"{label}: non-finite L at {i}");
            float.IsFinite(r).ShouldBeTrue($"{label}: non-finite R at {i}");
            maxAbs = Math.Max(maxAbs, Math.Max(MathF.Abs(l), MathF.Abs(r)));
        }

        maxAbs.ShouldBeLessThanOrEqualTo(1.0f, $"{label} clipped with peak {maxAbs:0.000}");
    }
}
