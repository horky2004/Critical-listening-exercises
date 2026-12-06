using System.Text.Json;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Audio.Dsp;
using CriticalListeningLab.Api.Features.TestSessions;

namespace CriticalListeningLab.Api.Domain.Evaluation;

public sealed class EqMatchEvaluator : IAnswerEvaluator
{
    public ExerciseType ExerciseType => ExerciseType.EqMatch;

    public AnswerEvaluationResult Evaluate(AnswerEvaluationContext context)
    {
        var config = ExerciseConfig.ParseEqMatch(context.Level.ConfigJson);
        if (string.IsNullOrWhiteSpace(context.Question.TargetJson))
        {
            throw new InvalidOperationException("Nedostaju ciljni EQ parametri pitanja.");
        }

        var target = JsonSerializer.Deserialize<EqMatchTarget>(context.Question.TargetJson, ExerciseConfig.JsonOptions)
                     ?? throw new InvalidOperationException("Neispravan TargetJson za EqMatch.");

        if (context.AnswerPayload is not { ValueKind: JsonValueKind.Object } payload
            || !payload.TryGetProperty("filters", out var filtersEl)
            || filtersEl.ValueKind != JsonValueKind.Array)
        {
            throw new BadRequestException("Odgovor mora sadrzavati polje 'filters' (niz EQ filtara).");
        }

        var allowedTypes = config.AllowedFilterTypes
            .Select(t => t.Trim().ToLowerInvariant())
            .ToHashSet();

        var studentFilters = new List<EqFilterSpec>();
        foreach (var item in filtersEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new BadRequestException("Svaki EQ filtar mora biti JSON objekt.");
            }

            if (!item.TryGetProperty("type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String)
            {
                throw new BadRequestException("Svaki EQ filtar mora imati polje 'type'.");
            }

            var type = typeEl.GetString()!.Trim().ToLowerInvariant();
            if (!allowedTypes.Contains(type))
            {
                throw new BadRequestException($"Tip filtra '{type}' nije dopusten na ovoj razini.");
            }

            if (!item.TryGetProperty("frequencyHz", out var freqEl)
                || freqEl.ValueKind != JsonValueKind.Number
                || !freqEl.TryGetDouble(out var freqHz)
                || !double.IsFinite(freqHz)
                || freqHz < 20.0
                || freqHz > 20000.0)
            {
                throw new BadRequestException("Frekvencija filtra mora biti izmedu 20 i 20000 Hz.");
            }

            double gainDb = 0.0;
            if (item.TryGetProperty("gainDb", out var gainEl) && gainEl.ValueKind == JsonValueKind.Number)
            {
                if (!gainEl.TryGetDouble(out gainDb) || !double.IsFinite(gainDb) || gainDb < -24.0 || gainDb > 24.0)
                {
                    throw new BadRequestException("Gain filtra mora biti izmedu -24 i +24 dB.");
                }
            }

            double q = 0.707;
            if (item.TryGetProperty("q", out var qEl) && qEl.ValueKind == JsonValueKind.Number)
            {
                if (!qEl.TryGetDouble(out q) || !double.IsFinite(q) || q < 0.1 || q > 18.0)
                {
                    throw new BadRequestException("Q faktor filtra mora biti izmedu 0.1 i 18.");
                }
            }

            if (type is EqFilterTypes.HighPass or EqFilterTypes.LowPass)
            {
                gainDb = 0.0;
            }

            studentFilters.Add(new EqFilterSpec(type, Math.Round(freqHz, 1), Math.Round(gainDb, 2), Math.Round(q, 3)));
        }

        if (studentFilters.Count == 0 || studentFilters.Count > config.MaxActiveFilters)
        {
            throw new BadRequestException(
                $"Broj filtara mora biti izmedu 1 i {config.MaxActiveFilters}.");
        }

        var (rmsDb, maxDeviationHz, maxDeviationDb) = EqFrequencyResponse.CompareResponses(
            target.Filters,
            studentFilters);

        var isCorrect = rmsDb <= config.ToleranceRmsDb + 1e-9;

        var studentAnswerJson = JsonSerializer.Serialize(new { filters = studentFilters }, ExerciseConfig.JsonOptions);
        var evaluationJson = JsonSerializer.Serialize(new
        {
            rmsDb,
            toleranceRmsDb = config.ToleranceRmsDb,
            maxDeviationHz,
            maxDeviationDb,
            targetFilters = target.Filters,
            studentFilters
        }, ExerciseConfig.JsonOptions);

        return new AnswerEvaluationResult(
            IsCorrect: isCorrect,
            NormalizedAnswerKey: $"{rmsDb:0.00} dB RMS",
            StudentAnswerJson: studentAnswerJson,
            EvaluationJson: evaluationJson,
            CorrectTargetJson: context.Question.TargetJson);
    }
}
