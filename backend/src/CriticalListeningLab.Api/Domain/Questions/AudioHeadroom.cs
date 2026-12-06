namespace CriticalListeningLab.Api.Domain.Questions;

/// <summary>
/// Zajednicke headroom konstante za klijentski Web Audio DSP kako bi izvorni (dry)
/// i ciljni (target) signali imali identicnu referentnu glasnocu bez klipinga.
/// </summary>
public static class AudioHeadroom
{
    public const double EqReferencePadDb = -6.0;
    public const double GainDifferenceReferencePadDb = -12.0;
    public const double RoughMixSummingHeadroomDb = -12.0;
}
