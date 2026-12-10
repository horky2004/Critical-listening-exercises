namespace CriticalListeningLab.Api.Domain.Questions;

public sealed record AdaptiveEqAnsweredTrial(
    int QuestionIndex,
    int FrequencyHz,
    double GainDb,
    bool IsCorrect);

public sealed record AdaptiveEqState(
    int StepIndex,
    double CurrentMagnitudeDb,
    int ConsecutiveCorrect,
    int ReversalCount,
    IReadOnlyList<double> ReversalsDb);

public sealed record AdaptiveEqTrialResult(
    int QuestionIndex,
    int FrequencyHz,
    double GainDb,
    bool IsCorrect,
    bool IsReversal);

public sealed record AdaptiveEqSummary(
    string Direction,
    double? ReliableThresholdDb,
    string ThresholdStatus,
    double? LowestCorrectDb,
    double MinGainReachedDb,
    double FinalGainDb,
    int ReversalCount,
    IReadOnlyList<AdaptiveEqTrialResult> Trials);

/// <summary>
/// Adaptivna 2-down / 1-up (Levitt) ljestvica za Promjenjivu ekvalizaciju.
/// Počinje na ±12 dB; 2 točna zaredom spuštaju dB (teže), 1 netočan diže dB (lakše).
/// </summary>
public static class AdaptiveEqStaircase
{
    public static readonly double[] DefaultLadderDb =
        [12.0, 10.0, 8.0, 6.0, 5.0, 4.0, 3.0, 2.5, 2.0, 1.5, 1.0, 0.5];

    public static AdaptiveEqState EvaluateProgress(
        AdaptiveEqConfig config,
        IReadOnlyList<AdaptiveEqAnsweredTrial> answered)
    {
        var (state, _) = Replay(config.GainLadderDb, answered);
        return state;
    }

    public static AdaptiveEqSummary ComputeSummary(
        AdaptiveEqConfig config,
        IReadOnlyList<AdaptiveEqAnsweredTrial> answered)
    {
        var ladder = config.GainLadderDb;
        var (state, trials) = Replay(ladder, answered);

        var maxDb = ladder[0];
        var minDb = ladder[^1];

        var minGainReached = trials.Count > 0
            ? trials.Min(t => Math.Abs(t.GainDb))
            : maxDb;

        var correctMagnitudes = trials
            .Where(t => t.IsCorrect)
            .Select(t => Math.Abs(t.GainDb))
            .ToList();
        double? lowestCorrect = correctMagnitudes.Count > 0 ? correctMagnitudes.Min() : null;

        var finalGain = trials.Count > 0
            ? Math.Abs(trials[^1].GainDb)
            : maxDb;

        var tailCount = Math.Min(10, trials.Count);
        var tail = trials.Skip(trials.Count - tailCount).ToList();
        var tailAvgDb = tail.Count > 0 ? tail.Average(t => Math.Abs(t.GainDb)) : maxDb;
        var tailCorrectRate = tail.Count > 0 ? tail.Count(t => t.IsCorrect) / (double)tail.Count : 0.0;

        string status;
        double? thresholdDb;

        if (state.ReversalsDb.Count < 2 && tailAvgDb >= maxDb - 0.5 && tailCorrectRate < 0.5)
        {
            status = "ceiling";
            thresholdDb = null;
        }
        else if (state.ReversalsDb.Count < 2 && tailAvgDb <= minDb + 0.25 && tailCorrectRate >= 0.7)
        {
            status = "floor";
            thresholdDb = minDb;
        }
        else if (state.ReversalsDb.Count >= 4)
        {
            var steady = state.ReversalsDb.Skip(2).ToList();
            if (steady.Count > 6)
            {
                steady = steady.Skip(steady.Count - 6).ToList();
            }

            status = "converged";
            thresholdDb = Math.Round(steady.Average(), 1);
        }
        else if (state.ReversalsDb.Count >= 2)
        {
            status = "converged";
            thresholdDb = Math.Round(state.ReversalsDb.Average(), 1);
        }
        else
        {
            status = "converged";
            thresholdDb = Math.Round(tailAvgDb, 1);
        }

        return new AdaptiveEqSummary(
            Direction: config.Direction,
            ReliableThresholdDb: thresholdDb,
            ThresholdStatus: status,
            LowestCorrectDb: lowestCorrect is not null ? Math.Round(lowestCorrect.Value, 1) : null,
            MinGainReachedDb: Math.Round(minGainReached, 1),
            FinalGainDb: Math.Round(finalGain, 1),
            ReversalCount: state.ReversalCount,
            Trials: trials);
    }

    private static (AdaptiveEqState State, List<AdaptiveEqTrialResult> Trials) Replay(
        IReadOnlyList<double> ladder,
        IReadOnlyList<AdaptiveEqAnsweredTrial> answered)
    {
        var stepIndex = 0;
        var consecutiveCorrect = 0;
        var lastDirection = 0; // -1 = harder (dB dropped), +1 = easier (dB rose)
        var reversals = new List<double>();
        var trials = new List<AdaptiveEqTrialResult>(answered.Count);

        foreach (var trial in answered)
        {
            var isReversal = false;
            var currentDb = ladder[stepIndex];

            if (trial.IsCorrect)
            {
                consecutiveCorrect++;
                if (consecutiveCorrect >= 2)
                {
                    consecutiveCorrect = 0;
                    if (lastDirection == 1)
                    {
                        reversals.Add(currentDb);
                        isReversal = true;
                    }

                    lastDirection = -1;
                    if (stepIndex < ladder.Count - 1)
                    {
                        stepIndex++;
                    }
                }
            }
            else
            {
                consecutiveCorrect = 0;
                if (lastDirection == -1)
                {
                    reversals.Add(currentDb);
                    isReversal = true;
                }

                lastDirection = 1;
                if (stepIndex > 0)
                {
                    stepIndex--;
                }
            }

            trials.Add(new AdaptiveEqTrialResult(
                trial.QuestionIndex,
                trial.FrequencyHz,
                Math.Round(trial.GainDb, 2),
                trial.IsCorrect,
                isReversal));
        }

        var state = new AdaptiveEqState(
            StepIndex: stepIndex,
            CurrentMagnitudeDb: ladder[stepIndex],
            ConsecutiveCorrect: consecutiveCorrect,
            ReversalCount: reversals.Count,
            ReversalsDb: reversals);

        return (state, trials);
    }
}
