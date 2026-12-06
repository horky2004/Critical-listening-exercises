namespace CriticalListeningLab.Api.Features.Audio.Dsp;

public sealed record StereoPcmBuffer(float[] Left, float[] Right, int SampleRate)
{
    public int FrameCount => Left.Length;

    public StereoPcmBuffer Copy() => new((float[])Left.Clone(), (float[])Right.Clone(), SampleRate);
}
