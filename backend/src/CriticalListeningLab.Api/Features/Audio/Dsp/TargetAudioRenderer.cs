using System.Text.Json;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.TestSessions;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Features.Audio.Dsp;

public interface ITargetAudioRenderer
{
    Task<byte[]> RenderWavAsync(TestSessionQuestion question, CancellationToken ct);
}

public sealed class TargetAudioRenderer(AppDbContext db, PcmAudioLoader loader) : ITargetAudioRenderer
{
    public async Task<byte[]> RenderWavAsync(TestSessionQuestion question, CancellationToken ct)
    {
        var type = question.TestSession.ExerciseLevel.ExerciseType;
        if (string.IsNullOrWhiteSpace(question.TargetJson))
        {
            throw new NotFoundException("Ciljni audio parametri nisu pronadeni.");
        }

        if (type == ExerciseType.RoughMixMemory
            && question.ReferenceLockedAt is not null
            && question.AnsweredAt is null)
        {
            throw new ForbiddenException(
                "Ciljni miks vise nije dostupan nakon prelaska na rekonstrukciju.",
                "reference-locked");
        }

        StereoPcmBuffer rendered = type switch
        {
            ExerciseType.EqBoostFrequency or ExerciseType.EqCutFrequency =>
                await RenderEqFrequencySweepAsync(question.TargetJson, ct),
            ExerciseType.StereoPan =>
                await RenderStereoPanAsync(question.TargetJson, ct),
            ExerciseType.GainDifference =>
                await RenderGainDifferenceAsync(question.TargetJson, ct),
            ExerciseType.EqMatch =>
                await RenderEqMatchAsync(question.TargetJson, ct),
            ExerciseType.DelayTimeChoice =>
                await RenderDelayAsync(question.TargetJson, ct),
            ExerciseType.CompressionMatch =>
                await RenderCompressionMatchAsync(question.TargetJson, ct),
            ExerciseType.RoughMixMemory =>
                await RenderRoughMixAsync(question.TargetJson, ct),
            _ => throw new InvalidOperationException($"Nepodrzan server-side render za {type}.")
        };

        return WavCodec.Encode16BitWav(rendered);
    }

    private async Task<StereoPcmBuffer> RenderEqFrequencySweepAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<EqFrequencySweepTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        var signedGain = string.Equals(target.Direction, "cut", StringComparison.OrdinalIgnoreCase)
            ? -Math.Abs(target.GainDb)
            : Math.Abs(target.GainDb);
        return DspProcessors.ApplyEqBands(
            pcm,
            [new EqFilterSpec(EqFilterTypes.Peaking, target.FrequencyHz, signedGain, target.Q)],
            DspProcessors.EqReferencePadDb);
    }

    private async Task<StereoPcmBuffer> RenderStereoPanAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<StereoPanTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        return DspProcessors.ApplyStereoPan(pcm, target.Pan);
    }

    private async Task<StereoPcmBuffer> RenderGainDifferenceAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<GainDifferenceTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        return DspProcessors.ApplyGainDifference(pcm, target.GainDb, DspProcessors.GainDifferenceReferencePadDb);
    }

    private async Task<StereoPcmBuffer> RenderEqMatchAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<EqMatchTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        return DspProcessors.ApplyEqBands(pcm, target.Filters, DspProcessors.EqReferencePadDb);
    }

    private async Task<StereoPcmBuffer> RenderDelayAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<DelayTimeTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        return DspProcessors.ApplyDelay(pcm, target.TargetDelayMs, target.Feedback, target.WetMix, target.LowPassHz);
    }

    private async Task<StereoPcmBuffer> RenderCompressionMatchAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<CompressorMatchTarget>(targetJson);
        var pcm = await LoadAssetPcmAsync(target.AssetId, ct);
        return DspProcessors.ApplyCompressor(
            pcm,
            target.Ratio,
            target.AttackMs,
            target.ReleaseMs,
            target.ThresholdDb,
            target.KneeDb);
    }

    private async Task<StereoPcmBuffer> RenderRoughMixAsync(string targetJson, CancellationToken ct)
    {
        var target = Deserialize<RoughMixTarget>(targetJson);
        var stems = new List<(StereoPcmBuffer Buffer, double GainDb)>(target.Stems.Count);
        foreach (var stem in target.Stems)
        {
            var pcm = await LoadAssetPcmAsync(stem.AssetId, ct);
            stems.Add((pcm, stem.GainDb));
        }

        return DspProcessors.MixStems(stems);
    }

    private async Task<StereoPcmBuffer> LoadAssetPcmAsync(Guid assetId, CancellationToken ct)
    {
        var asset = await db.AudioAssets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == assetId && a.IsEnabled, ct)
                    ?? throw new NotFoundException("Audio asset nije pronaden.");
        return await loader.LoadAsync(asset.StorageKey, ct);
    }

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, ExerciseConfig.JsonOptions)
        ?? throw new InvalidOperationException($"Neispravan target JSON za {typeof(T).Name}.");
}
