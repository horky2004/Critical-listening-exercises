using System.Net;
using System.Net.Http.Json;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.TestSessions;
using CriticalListeningLab.Tests.Api;
using CriticalListeningLab.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CriticalListeningLab.Tests.Questions;

public class AdaptiveEqTests
{
    private static readonly AdaptiveEqConfig BoostConfig = new(
        AdaptiveEqDirections.Boost,
        [125, 250, 500, 1000, 2000, 4000, 8000],
        AdaptiveEqStaircase.DefaultLadderDb,
        1.0);

    [Fact]
    public void Staircase_follows_two_down_one_up_rules()
    {
        // 1 correct does not drop dB yet
        var s1 = AdaptiveEqStaircase.EvaluateProgress(BoostConfig, [
            new(1, 1000, 12.0, true)
        ]);
        s1.CurrentMagnitudeDb.ShouldBe(12.0);
        s1.ConsecutiveCorrect.ShouldBe(1);

        // 2 correct in a row drops 12 -> 10 dB and resets streak
        var s2 = AdaptiveEqStaircase.EvaluateProgress(BoostConfig, [
            new(1, 1000, 12.0, true),
            new(2, 500, 12.0, true)
        ]);
        s2.CurrentMagnitudeDb.ShouldBe(10.0);
        s2.ConsecutiveCorrect.ShouldBe(0);

        // 1 wrong rises 10 -> 12 dB and counts as a reversal
        var s3 = AdaptiveEqStaircase.EvaluateProgress(BoostConfig, [
            new(1, 1000, 12.0, true),
            new(2, 500, 12.0, true),
            new(3, 2000, 10.0, false)
        ]);
        s3.CurrentMagnitudeDb.ShouldBe(12.0);
        s3.ConsecutiveCorrect.ShouldBe(0);
        s3.ReversalCount.ShouldBe(1);
    }

    [Fact]
    public void Summary_reports_floor_when_all_40_correct()
    {
        var ladder = BoostConfig.GainLadderDb;
        var trials = new List<AdaptiveEqAnsweredTrial>();
        var step = 0;
        var streak = 0;
        for (var i = 1; i <= 40; i++)
        {
            trials.Add(new(i, 1000, ladder[step], true));
            streak++;
            if (streak == 2)
            {
                streak = 0;
                if (step < ladder.Count - 1) step++;
            }
        }

        var summary = AdaptiveEqStaircase.ComputeSummary(BoostConfig, trials);
        summary.ThresholdStatus.ShouldBe("floor");
        summary.ReliableThresholdDb.ShouldBe(0.5);
        summary.LowestCorrectDb.ShouldBe(0.5);
        summary.Trials.Count.ShouldBe(40);
    }

    [Fact]
    public void Summary_reports_ceiling_when_all_40_wrong()
    {
        var trials = Enumerable.Range(1, 40)
            .Select(i => new AdaptiveEqAnsweredTrial(i, 1000, 12.0, false))
            .ToList();

        var summary = AdaptiveEqStaircase.ComputeSummary(BoostConfig, trials);
        summary.ThresholdStatus.ShouldBe("ceiling");
        summary.ReliableThresholdDb.ShouldBeNull();
        summary.LowestCorrectDb.ShouldBeNull();
    }

    [Fact]
    public void Summary_converges_to_true_threshold_from_reversals()
    {
        // Simulated student whose ear reliably detects >= 3.0 dB and misses < 3.0 dB
        var ladder = BoostConfig.GainLadderDb;
        var trials = new List<AdaptiveEqAnsweredTrial>();
        var step = 0;
        var streak = 0;
        for (var i = 1; i <= 40; i++)
        {
            var db = ladder[step];
            var correct = db >= 3.0;
            trials.Add(new(i, 1000, db, correct));
            if (correct)
            {
                streak++;
                if (streak == 2)
                {
                    streak = 0;
                    if (step < ladder.Count - 1) step++;
                }
            }
            else
            {
                streak = 0;
                if (step > 0) step--;
            }
        }

        var summary = AdaptiveEqStaircase.ComputeSummary(BoostConfig, trials);
        summary.ThresholdStatus.ShouldBe("converged");
        summary.ReliableThresholdDb.ShouldNotBeNull();
        summary.ReliableThresholdDb!.Value.ShouldBeInRange(2.5, 3.2);
        summary.ReversalCount.ShouldBeGreaterThanOrEqualTo(6);
    }

    [Fact]
    public void Summary_scores_last_15_trials_and_rewards_strong_finish()
    {
        // Early oscillations around 6-8 dB (trials 1-25), then strong finish down to 1.5 dB (trials 26-40)
        var ladder = BoostConfig.GainLadderDb;
        var trials = new List<AdaptiveEqAnsweredTrial>();
        var step = 0;
        var streak = 0;
        for (var i = 1; i <= 40; i++)
        {
            var db = ladder[step];
            var correct = i <= 25 ? db >= 8.0 : true;
            trials.Add(new(i, 1000, db, correct));
            if (correct)
            {
                streak++;
                if (streak == 2)
                {
                    streak = 0;
                    if (step < ladder.Count - 1) step++;
                }
            }
            else
            {
                streak = 0;
                if (step > 0) step--;
            }
        }

        var summary = AdaptiveEqStaircase.ComputeSummary(BoostConfig, trials);
        summary.ThresholdStatus.ShouldBe("converged");
        summary.ReliableThresholdDb.ShouldNotBeNull();
        var expectedLast15Avg = Math.Round(trials.Skip(25).Average(t => Math.Abs(t.GainDb)), 1);
        summary.ReliableThresholdDb!.Value.ShouldBe(expectedLast15Avg);
        summary.ReliableThresholdDb.Value.ShouldBeLessThan(5.0);
    }

    [Theory]
    [InlineData("boost", 7, true)]
    [InlineData("cut", 7, false)]
    [InlineData("combined", 7, null)]
    public async Task AdaptiveEq_full_40_trial_session_adjusts_gain_and_computes_threshold(
        string segmentKey, int expectedOptionCount, bool? expectedPositiveSign)
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await ProgressFixtures.DisableGuidedProgressionAsync(factory.Services);

        var levelId = SeedIds.Level("adaptive-eq", segmentKey, 1);

        // Preview uses eqBand mode with pink noise + briefing rules
        var previewRes = await client.GetAsync(
            $"/api/modules/adaptive-eq/sources/{CatalogSeeder.MixedSourceSlug}/levels/{levelId}/preview");
        previewRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await previewRes.Content.ReadFromJsonAsync<PreviewResponse>(ApiJson.Options);
        preview.ShouldNotBeNull();
        preview.Mode.ShouldBe("eqBand");
        preview.Briefing.ShouldNotBeNull();
        preview.Briefing!.ExerciseType.ShouldBe(ExerciseType.AdaptiveEq);
        preview.Briefing.QuestionCount.ShouldBe(40);

        // Start session -> starts at ±12 dB
        var createRes = await client.PostAsJsonAsync(
            "/api/test-sessions",
            new StartSessionRequest("adaptive-eq", CatalogSeeder.MixedSourceSlug, levelId));
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var session = await createRes.Content.ReadFromJsonAsync<SessionView>(ApiJson.Options);
        session.ShouldNotBeNull();
        session.QuestionCount.ShouldBe(40);
        session.CurrentQuestion.ShouldNotBeNull();
        session.CurrentQuestion!.AnswerOptions.Count.ShouldBe(expectedOptionCount);
        Math.Abs(session.CurrentQuestion.Eq!.GainDb).ShouldBe(12.0);
        if (expectedPositiveSign == true) session.CurrentQuestion.Eq.GainDb.ShouldBe(12.0);
        if (expectedPositiveSign == false) session.CurrentQuestion.Eq.GainDb.ShouldBe(-12.0);

        var currentQuestion = session.CurrentQuestion;
        var sawBoost = false;
        var sawCut = false;
        AnswerView? finalAnswer = null;

        for (var i = 1; i <= 40; i++)
        {
            if (currentQuestion.Eq!.GainDb > 0) sawBoost = true;
            if (currentQuestion.Eq.GainDb < 0) sawCut = true;

            // Read correct key from DB for deterministic simulation (~3 dB ear)
            string correctKey;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                correctKey = await db.TestSessionQuestions.AsNoTracking()
                    .Where(q => q.TestSessionId == session.SessionId && q.QuestionIndex == i)
                    .Select(q => q.CorrectAnswerKey)
                    .SingleAsync();
            }

            var mag = Math.Abs(currentQuestion.Eq.GainDb);
            var answerCorrectly = mag >= 3.0;
            var pickedKey = answerCorrectly
                ? correctKey
                : currentQuestion.AnswerOptions.First(o => o.Key != correctKey).Key;

            var res = await client.PostAsJsonAsync(
                $"/api/test-sessions/{session.SessionId}/questions/{i}/answer",
                new { answerKey = pickedKey });
            res.StatusCode.ShouldBe(HttpStatusCode.OK);
            var answer = await res.Content.ReadFromJsonAsync<AnswerView>(ApiJson.Options);
            answer.ShouldNotBeNull();
            answer.IsCorrect.ShouldBe(answerCorrectly);

            // Verify Q3 dropped to 10 dB after 2 correct answers at 12 dB
            if (i == 2)
            {
                Math.Abs(answer.NextQuestion!.Eq!.GainDb).ShouldBe(10.0);
            }

            if (i < 40)
            {
                answer.NextQuestion.ShouldNotBeNull();
                currentQuestion = answer.NextQuestion!;
            }
            else
            {
                finalAnswer = answer;
            }
        }

        if (segmentKey == "combined")
        {
            sawBoost.ShouldBeTrue();
            sawCut.ShouldBeTrue();
        }

        finalAnswer.ShouldNotBeNull();
        finalAnswer!.Result.ShouldNotBeNull();
        finalAnswer.Result!.AdaptiveEq.ShouldNotBeNull();
        finalAnswer.Result.AdaptiveEq!.Direction.ShouldBe(segmentKey);
        finalAnswer.Result.AdaptiveEq.ThresholdStatus.ShouldBe("converged");
        finalAnswer.Result.AdaptiveEq.ReliableThresholdDb!.Value.ShouldBeInRange(2.5, 3.2);
        finalAnswer.Result.AdaptiveEq.Trials.Count.ShouldBe(40);

        // Reloading completed session preserves AdaptiveEq summary
        var reloaded = await (await client.GetAsync($"/api/test-sessions/{session.SessionId}")).Content
            .ReadFromJsonAsync<SessionView>(ApiJson.Options);
        reloaded!.Result!.AdaptiveEq.ShouldNotBeNull();
        reloaded.Result.AdaptiveEq!.ReliableThresholdDb.ShouldBe(finalAnswer.Result.AdaptiveEq.ReliableThresholdDb);

        // Tree exposes best threshold in dB for the variant card
        var tree = await (await client.GetAsync(
            $"/api/modules/adaptive-eq/sources/{CatalogSeeder.MixedSourceSlug}/tree")).Content
            .ReadFromJsonAsync<TreeResponse>(ApiJson.Options);
        var treeLevel = tree!.Segments.Single(s => s.Key == segmentKey).Levels.Single();
        treeLevel.AttemptCount.ShouldBe(1);
        treeLevel.BestThresholdDb.ShouldBe(finalAnswer.Result.AdaptiveEq.ReliableThresholdDb);
        treeLevel.BestThresholdStatus.ShouldBe("converged");
    }
}
