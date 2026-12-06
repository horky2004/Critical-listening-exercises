using System.Buffers.Binary;
using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace CriticalListeningLab.Api.Features.Audio.Dsp;

public sealed class PcmAudioLoader(IAudioStorage storage, IMemoryCache cache)
{
    public async Task<StereoPcmBuffer> LoadAsync(string storageKey, CancellationToken ct)
    {
        var delivery = await storage.GetAsync(storageKey, ct);
        if (delivery is not AudioDelivery.Stream streamDelivery)
        {
            throw new InvalidOperationException(
                "Server-side DSP trenutno zahtijeva lokalni stream iz IAudioStorage.");
        }

        var cacheKey = $"pcm:{storageKey}:{streamDelivery.ETag}";
        if (cache.TryGetValue<StereoPcmBuffer>(cacheKey, out var cached) && cached is not null)
        {
            await streamDelivery.Content.DisposeAsync();
            return cached;
        }

        byte[] rawBytes;
        await using (streamDelivery.Content)
        {
            using var ms = new MemoryStream((int)Math.Min(streamDelivery.Length, int.MaxValue));
            await streamDelivery.Content.CopyToAsync(ms, ct);
            rawBytes = ms.ToArray();
        }

        var decoded = WavCodec.LooksLikeWav(rawBytes)
            ? WavCodec.Decode(rawBytes)
            : await DecodeWithFfmpegAsync(rawBytes, ct);

        cache.Set(cacheKey, decoded, new MemoryCacheEntryOptions
        {
            SlidingExpiration = TimeSpan.FromMinutes(30)
        });

        return decoded;
    }

    private static async Task<StereoPcmBuffer> DecodeWithFfmpegAsync(byte[] inputBytes, CancellationToken ct)
    {
        const int targetRate = 44100;
        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = $"-v error -i pipe:0 -f f32le -ac 2 -ar {targetRate} pipe:1",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)
                            ?? throw new InvalidOperationException("Nije moguce pokrenuti ffmpeg za dekodiranje audija.");

        var writeTask = Task.Run(async () =>
        {
            await process.StandardInput.BaseStream.WriteAsync(inputBytes, ct);
            await process.StandardInput.BaseStream.FlushAsync(ct);
            process.StandardInput.Close();
        }, ct);

        using var output = new MemoryStream();
        var readOutTask = process.StandardOutput.BaseStream.CopyToAsync(output, ct);
        var readErrTask = process.StandardError.ReadToEndAsync(ct);

        await Task.WhenAll(writeTask, readOutTask, readErrTask);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg dekodiranje nije uspjelo: {readErrTask.Result}");
        }

        var bytes = output.ToArray();
        var frameCount = bytes.Length / 8;
        var left = new float[frameCount];
        var right = new float[frameCount];
        var span = bytes.AsSpan();

        for (var i = 0; i < frameCount; i++)
        {
            left[i] = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(i * 8, 4));
            right[i] = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(i * 8 + 4, 4));
        }

        return new StereoPcmBuffer(left, right, targetRate);
    }
}
