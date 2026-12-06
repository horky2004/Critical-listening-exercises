namespace CriticalListeningLab.Api.Domain.Entities;

/// <summary>
/// Jedna audio varijanta izvora. <c>StorageKey</c> je jedina veza s
/// filesystemom i zna je isklucivo <c>IAudioStorage</c>; poslovna logika
/// i API rade samo s <c>Id</c>.
/// </summary>
public class AudioAsset
{
    public Guid Id { get; set; }

    public Guid AudioSourceId { get; set; }
    public AudioSource AudioSource { get; set; } = null!;

    /// <summary>
    /// "full" za EQ; "uncompressed", "light", "heavy", "ratio-2", "ratio-4",
    /// "ratio-12" za Compression.
    /// </summary>
    public required string VariantSlug { get; set; }

    /// <summary>Relativni put, npr. "compression/drums/ratio-12.mp3".</summary>
    public required string StorageKey { get; set; }

    /// <summary>"audio/flac" za EQ, "audio/mpeg" za Compression.</summary>
    public required string MimeType { get; set; }

    public int DurationMs { get; set; }

    public int SampleRate { get; set; }

    /// <summary>
    /// Izmjerena integrirana glasnoca. Sluzi kao dokumentacija gain-matchinga
    /// da admin moze provjeriti jesu li varijante izjednacene.
    /// NE koristi se za runtime normalizaciju.
    /// </summary>
    public double? IntegratedLufs { get; set; }

    /// <summary>Kategorija izvora za nasumicni odabir u prosirenim vjezbama.</summary>
    public AudioCategory? Category { get; set; }

    /// <summary>Broj kanala (1 = mono, 2 = stereo).</summary>
    public int ChannelCount { get; set; } = 2;

    /// <summary>Kljuc grupe vremenski poravnatih stemova za EX08 (npr. "song-01").</summary>
    public string? StemGroupKey { get; set; }

    /// <summary>Uloga stema unutar grupe za EX08 ("drums", "guitar", "bass", "vocal").</summary>
    public string? StemRole { get; set; }

    /// <summary>Oznacava smije li se asset birati iz zajednickog bazena za prosirene vjezbe.</summary>
    public bool IsPoolEligible { get; set; }

    public bool IsEnabled { get; set; }
}
