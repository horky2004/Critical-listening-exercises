namespace CriticalListeningLab.Api.Domain;

/// <summary>Rola korisnika. Cuva se u bazi, ne u Entra App Roles (odluka 13).</summary>
public enum UserRole
{
    Student = 0,
    Admin = 1
}

/// <summary>
/// Kategorija audio izvora za nasumicni odabir u prosirenim vjezbama.
/// </summary>
public enum AudioCategory
{
    FullMix = 1,
    Drums = 2,
    AcousticGuitar = 3,
    Guitar = 4,
    Bass = 5,
    Vocal = 6
}

/// <summary>
/// Tip vjezbe. Odreduje koji generator pitanja i evaluator se koriste te kako se
/// interpretira <c>ExerciseLevel.ConfigJson</c>.
/// Novi tip vjezbe = novi clan + generator + evaluator, bez mijenjanja postojecih vrijednosti.
/// </summary>
public enum ExerciseType
{
    /// <summary>"Koja je frekvencija promijenjena?" - odgovor je frekvencija u Hz.</summary>
    EqFrequency = 0,

    /// <summary>"Koja frekvencija i u kojem smjeru?" - odgovor je npr. "2000:boost".</summary>
    EqFrequencyAndDirection = 1,

    /// <summary>Odabir iz konfiguriranih opcija - binarno, kolicina ili ratio.</summary>
    CompressionChoice = 2,

    /// <summary>EX01: EQ Boost - prepoznavanje frekvencije na logaritamskoj skali (20 Hz - 20 kHz).</summary>
    EqBoostFrequency = 3,

    /// <summary>EX02: EQ Cut - prepoznavanje frekvencije na logaritamskoj skali (20 Hz - 20 kHz).</summary>
    EqCutFrequency = 4,

    /// <summary>EX03: Stereo panorama (-100 do +100).</summary>
    StereoPan = 5,

    /// <summary>EX04: Detekcija promjene glasnoce (-12 dB do +12 dB).</summary>
    GainDifference = 6,

    /// <summary>EX05: EQ Match - rekonstrukcija EQ obrade.</summary>
    EqMatch = 7,

    /// <summary>EX06: Detekcija vremena kasnjenja (odabir izmedu 2 opcije).</summary>
    DelayTimeChoice = 8,

    /// <summary>EX07: Parametri kompresora - rekonstrukcija parametara kompresora.</summary>
    CompressionMatch = 9,

    /// <summary>EX08: Grubi miks po sjecanju (4 stema).</summary>
    RoughMixMemory = 10,

    /// <summary>EX09: Promjenjiva ekvalizacija - adaptivna EQ vjezba (2-down / 1-up).</summary>
    AdaptiveEq = 11
}

public static class ExerciseTypeExtensions
{
    public static bool IsExpanded(this ExerciseType type) => (int)type >= 3;
}

public enum TestSessionStatus
{
    InProgress = 0,
    Completed = 1,
    Abandoned = 2
}

/// <summary>
/// Vrsta uvjeta za otkljucavanje levela. Zasad postoji samo jedna,
/// ali enum ostavlja prostor za druge uvjete bez mijenjanja sheme (odluka 6).
/// </summary>
public enum UnlockRequirementType
{
    PassedLevel = 0
}

/// <summary>
/// Stanje levela za jednog studenta na jednom audio izvoru.
/// Izvedeno, nikad se ne sprema u bazu (odluka 5).
/// </summary>
public enum LevelStatus
{
    /// <summary>Zahtjevi za otkljucavanje nisu zadovoljeni.</summary>
    Locked = 0,

    /// <summary>Dostupan, ali nijedan test jos nije zavrsen.</summary>
    Unlocked = 1,

    /// <summary>Barem jedan test zavrsen, ali level nikad nije prosao.</summary>
    InProgress = 2,

    /// <summary>Prosao barem jednom.</summary>
    Completed = 3
}

/// <summary>Kategorija povratne informacije koju šalje student.</summary>
public enum FeedbackCategory
{
    Bug = 1,
    Suggestion = 2,
    General = 3
}
