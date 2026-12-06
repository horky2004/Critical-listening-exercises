using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.TestSessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CriticalListeningLab.Tests.Api;

public class ExpandedExercisesApiTests
{
    [Theory]
    [InlineData("eq-frequency", "boost", 1)]
    [InlineData("eq-frequency", "cut", 1)]
    [InlineData("stereo-pan", "pan", 1)]
    [InlineData("gain-difference", "gain", 1)]
    [InlineData("eq-match", "match", 1)]
    [InlineData("delay-time", "delay", 1)]
    [InlineData("compression-match", "comp-match", 1)]
    [InlineData("rough-mix", "mix", 1)]
    public async Task Expanded_exercise_renders_valid_wav_and_hides_target_before_answer(
        string moduleSlug, string segmentKey, int levelNumber)
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var levelId = SeedIds.Level(moduleSlug, segmentKey, levelNumber);

        // Briefing preview works for every expanded level
        var previewRes = await client.GetAsync(
            $"/api/modules/{moduleSlug}/sources/{CatalogSeeder.MixedSourceSlug}/levels/{levelId}/preview");
        previewRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await previewRes.Content.ReadFromJsonAsync<PreviewResponse>(ApiJson.Options);
        preview.ShouldNotBeNull();
        preview.Mode.ShouldBe("briefing");

        // Start session
        var createRes = await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest(moduleSlug, CatalogSeeder.MixedSourceSlug, levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var rawJson = await createRes.Content.ReadAsStringAsync();
        rawJson.ShouldNotContain("targetJson", Case.Insensitive);
        rawJson.ShouldNotContain("targetDelayMs", Case.Insensitive);
        rawJson.ShouldNotContain("targetPan", Case.Insensitive);

        var session = JsonSerializer.Deserialize<SessionView>(rawJson, ApiJson.Options);
        session.ShouldNotBeNull();
        session.CurrentQuestion.ShouldNotBeNull();

        // Target WAV audio is rendered on demand with no-store
        var wavRes = await client.GetAsync(session.CurrentQuestion!.Audio.Url);
        wavRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        wavRes.Content.Headers.ContentType!.MediaType.ShouldBe("audio/wav");
        wavRes.Headers.CacheControl!.NoStore.ShouldBeTrue();

        var wavBytes = await wavRes.Content.ReadAsByteArrayAsync();
        wavBytes.Length.ShouldBeGreaterThan(44);
        // RIFF....WAVE header
        wavBytes[0].ShouldBe((byte)'R');
        wavBytes[1].ShouldBe((byte)'I');
        wavBytes[2].ShouldBe((byte)'F');
        wavBytes[3].ShouldBe((byte)'F');
        wavBytes[8].ShouldBe((byte)'W');
        wavBytes[9].ShouldBe((byte)'A');
        wavBytes[10].ShouldBe((byte)'V');
        wavBytes[11].ShouldBe((byte)'E');

        // Dry audio (if present) is also fetchable
        if (session.CurrentQuestion.DryAudio is not null)
        {
            var dryRes = await client.GetAsync(session.CurrentQuestion.DryAudio.Url);
            dryRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Stem audios (EX08) are all fetchable
        if (session.CurrentQuestion.StemAudios is { Count: > 0 })
        {
            session.CurrentQuestion.StemAudios.Count.ShouldBe(4);
            foreach (var stem in session.CurrentQuestion.StemAudios)
            {
                var stemRes = await client.GetAsync(stem.Url);
                stemRes.StatusCode.ShouldBe(HttpStatusCode.OK);
            }
        }
    }

    [Fact]
    public async Task RoughMix_lock_reference_enforces_403_until_answered_then_unlocks()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var levelId = SeedIds.Level("rough-mix", "mix", 1);
        var createRes = await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("rough-mix", CatalogSeeder.MixedSourceSlug, levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var session = await createRes.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();
        var q1 = session.CurrentQuestion!;
        q1.ReferenceLocked.ShouldBeFalse();

        // Phase 1: Reference audio is available before locking
        (await client.GetAsync(q1.Audio.Url)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Transition to Phase 2: lock reference on backend
        var lockRes = await client.PostAsync(
            $"/api/test-sessions/{session.SessionId}/questions/1/lock-reference", null);
        lockRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Reload session (simulates browser refresh) -> referenceLocked persists!
        var reloaded = await (await client.GetAsync($"/api/test-sessions/{session.SessionId}")).Content
            .ReadFromJsonAsync<SessionView>(ApiJson.Options);
        reloaded!.CurrentQuestion!.ReferenceLocked.ShouldBeTrue();

        // Phase 2: Fetching target reference mix MUST be forbidden (403 reference-locked)
        var lockedAudioRes = await client.GetAsync(q1.Audio.Url);
        lockedAudioRes.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var errorBody = await lockedAudioRes.Content.ReadAsStringAsync();
        errorBody.ShouldContain("reference-locked");

        // Submit answer for question 1
        var answerRes = await client.PostAsJsonAsync(
            $"/api/test-sessions/{session.SessionId}/questions/1/answer",
            new
            {
                answer = new
                {
                    gainsDb = new { drums = 0.0, guitar = -2.0, bass = -1.0, vocal = 1.0 }
                }
            });
        answerRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var answerView = await answerRes.Content.ReadFromJsonAsync<AnswerView>(ApiJson.Options);
        answerView.ShouldNotBeNull();
        answerView.Evaluation.ShouldNotBeNull();
        answerView.Evaluation!.Value.TryGetProperty("relativeRmsDb", out _).ShouldBeTrue();

        // Phase 3: After answering, target reference mix is unlocked again for post-answer comparison!
        var unlockedAudioRes = await client.GetAsync(q1.Audio.Url);
        unlockedAudioRes.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Passing_expanded_level_unlocks_next_level_in_tree()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var l1 = SeedIds.Level("stereo-pan", "pan", 1);
        var l2 = SeedIds.Level("stereo-pan", "pan", 2);

        // L2 starts locked
        var beforeTree = await (await client.GetAsync(
            $"/api/modules/stereo-pan/sources/{CatalogSeeder.MixedSourceSlug}/tree")).Content
            .ReadFromJsonAsync<TreeResponse>(ApiJson.Options);
        beforeTree!.Segments[0].Levels.Single(l => l.LevelId == l1).Status.ShouldBe(LevelStatus.Unlocked);
        beforeTree.Segments[0].Levels.Single(l => l.LevelId == l2).Status.ShouldBe(LevelStatus.Locked);

        var session = await (await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("stereo-pan", CatalogSeeder.MixedSourceSlug, l1))).Content
            .ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();

        // Read targets from DB inside test scope to deterministically pass L1
        Dictionary<int, int> targetPans;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var questions = await db.TestSessionQuestions.AsNoTracking()
                .Where(q => q.TestSessionId == session.SessionId)
                .OrderBy(q => q.QuestionIndex)
                .ToListAsync();
            targetPans = questions.ToDictionary(
                q => q.QuestionIndex,
                q => JsonSerializer.Deserialize<StereoPanTarget>(q.TargetJson!, ExerciseConfig.JsonOptions)!.Pan);
        }

        AnswerView? last = null;
        for (var i = 1; i <= session.QuestionCount; i++)
        {
            var res = await client.PostAsJsonAsync(
                $"/api/test-sessions/{session.SessionId}/questions/{i}/answer",
                new { answer = new { pan = targetPans[i] } });
            res.StatusCode.ShouldBe(HttpStatusCode.OK);
            last = await res.Content.ReadFromJsonAsync<AnswerView>(ApiJson.Options);
            last!.IsCorrect.ShouldBeTrue();
        }

        last.ShouldNotBeNull();
        last.Result.ShouldNotBeNull();
        last.Result!.Passed.ShouldBeTrue();
        last.Result.CorrectAnswers.ShouldBe(6);
        last.Result.NewlyUnlockedLevels.ShouldContain(u => u.LevelId == l2);

        // Verify tree now shows L1 Passed and L2 Unlocked
        var afterTree = await (await client.GetAsync(
            $"/api/modules/stereo-pan/sources/{CatalogSeeder.MixedSourceSlug}/tree")).Content
            .ReadFromJsonAsync<TreeResponse>(ApiJson.Options);
        afterTree!.Segments[0].Levels.Single(l => l.LevelId == l1).Status.ShouldBe(LevelStatus.Completed);
        afterTree.Segments[0].Levels.Single(l => l.LevelId == l2).Status.ShouldBe(LevelStatus.Unlocked);
    }
}
