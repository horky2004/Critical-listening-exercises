using System.Buffers.Binary;
using System.Text;

namespace CriticalListeningLab.Api.Features.Audio.Dsp;

/// <summary>
/// Cisti C# RIFF/WAVE dekoder i 16-bit PCM enkoder bez vanjskih native ovisnosti.
/// </summary>
public static class WavCodec
{
    public static bool LooksLikeWav(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 12
        && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
        && bytes[8] == (byte)'W' && bytes[9] == (byte)'A' && bytes[10] == (byte)'V' && bytes[11] == (byte)'E';

    public static StereoPcmBuffer Decode(ReadOnlySpan<byte> bytes)
    {
        if (!LooksLikeWav(bytes))
        {
            throw new InvalidOperationException("Ulaz nije valjan RIFF/WAVE fajl.");
        }

        ushort audioFormat = 0;
        ushort channels = 0;
        int sampleRate = 0;
        ushort bitsPerSample = 0;
        ReadOnlySpan<byte> data = default;
        var hasFmt = false;
        var hasData = false;

        var offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            var chunkId = Encoding.ASCII.GetString(bytes.Slice(offset, 4));
            var chunkSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 4, 4));
            offset += 8;
            if (chunkSize < 0 || offset + chunkSize > bytes.Length)
            {
                chunkSize = Math.Max(0, Math.Min(chunkSize, bytes.Length - offset));
            }

            var chunk = bytes.Slice(offset, chunkSize);
            if (chunkId == "fmt " && chunkSize >= 16)
            {
                audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(chunk[0..2]);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..4]);
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..8]);
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..16]);
                if (audioFormat == 0xFFFE && chunkSize >= 40)
                {
                    // WAVE_FORMAT_EXTENSIBLE: subformat GUID first 2 bytes indicate PCM (1) or IEEE float (3).
                    audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(chunk[24..26]);
                }

                hasFmt = true;
            }
            else if (chunkId == "data")
            {
                data = chunk;
                hasData = true;
            }

            offset += chunkSize + (chunkSize & 1);
        }

        if (!hasFmt || !hasData || channels is < 1 or > 2 || sampleRate <= 0)
        {
            throw new InvalidOperationException("WAV zaglavlje nije podrzano (ocekivan mono ili stereo PCM/float).");
        }

        var bytesPerSample = bitsPerSample / 8;
        if (bytesPerSample <= 0)
        {
            throw new InvalidOperationException("Neispravna dubina bita u WAV fajlu.");
        }

        var frameStride = bytesPerSample * channels;
        var frameCount = data.Length / frameStride;
        var left = new float[frameCount];
        var right = new float[frameCount];

        for (var i = 0; i < frameCount; i++)
        {
            var frameOffset = i * frameStride;
            var l = ReadSample(data.Slice(frameOffset, bytesPerSample), audioFormat, bitsPerSample);
            var r = channels == 2
                ? ReadSample(data.Slice(frameOffset + bytesPerSample, bytesPerSample), audioFormat, bitsPerSample)
                : l;
            left[i] = l;
            right[i] = r;
        }

        return new StereoPcmBuffer(left, right, sampleRate);
    }

    public static byte[] Encode16BitWav(StereoPcmBuffer buffer)
    {
        const ushort channels = 2;
        const ushort bitsPerSample = 16;
        const ushort blockAlign = channels * (bitsPerSample / 8);
        var dataBytes = buffer.FrameCount * blockAlign;
        var output = new byte[44 + dataBytes];

        Encoding.ASCII.GetBytes("RIFF", output.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(4, 4), 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE", output.AsSpan(8, 4));
        Encoding.ASCII.GetBytes("fmt ", output.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(20, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(22, 2), channels);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(24, 4), buffer.SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(28, 4), buffer.SampleRate * blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(32, 2), blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(34, 2), bitsPerSample);
        Encoding.ASCII.GetBytes("data", output.AsSpan(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(40, 4), dataBytes);

        var span = output.AsSpan(44);
        for (var i = 0; i < buffer.FrameCount; i++)
        {
            var l = (short)Math.Clamp(MathF.Round(buffer.Left[i] * 32767f), -32768f, 32767f);
            var r = (short)Math.Clamp(MathF.Round(buffer.Right[i] * 32767f), -32768f, 32767f);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(i * 4, 2), l);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(i * 4 + 2, 2), r);
        }

        return output;
    }

    /// <summary>Generira deterministicki sinteticki stereo WAV za testove i validaciju DSP-a.</summary>
    public static byte[] GenerateSyntheticWav(
        int sampleRate, double durationSeconds, double[] frequenciesHz, float peakAmplitude = 0.125f, bool pulsed = false)
    {
        var frames = (int)(sampleRate * durationSeconds);
        var left = new float[frames];
        var right = new float[frames];
        var scale = peakAmplitude / Math.Max(1, frequenciesHz.Length);

        for (var i = 0; i < frames; i++)
        {
            var t = (double)i / sampleRate;
            var env = 1.0;
            if (pulsed)
            {
                var beatPhase = (t * 4.0) % 1.0;
                env = beatPhase < 0.08 ? 1.0 : Math.Exp(-(beatPhase - 0.08) * 14.0) * 0.25 + 0.05;
            }

            double sample = 0;
            for (var f = 0; f < frequenciesHz.Length; f++)
            {
                sample += Math.Sin(2.0 * Math.PI * frequenciesHz[f] * t);
            }

            var val = (float)(sample * scale * env);
            left[i] = val;
            right[i] = val;
        }

        return Encode16BitWav(new StereoPcmBuffer(left, right, sampleRate));
    }

    private static float ReadSample(ReadOnlySpan<byte> sample, ushort audioFormat, ushort bitsPerSample) =>
        (audioFormat, bitsPerSample) switch
        {
            (1, 16) => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
            (1, 24) => ReadInt24(sample) / 8388608f,
            (1, 32) => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f,
            (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(sample),
            _ => throw new InvalidOperationException(
                $"Nepodrzan WAV format: format={audioFormat}, bits={bitsPerSample}.")
        };

    private static int ReadInt24(ReadOnlySpan<byte> b)
    {
        var value = b[0] | (b[1] << 8) | (b[2] << 16);
        if ((value & 0x800000) != 0)
        {
            value |= unchecked((int)0xFF000000);
        }

        return value;
    }
}
