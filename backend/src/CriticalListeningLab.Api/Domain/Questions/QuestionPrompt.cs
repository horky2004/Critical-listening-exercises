namespace CriticalListeningLab.Api.Domain.Questions;

public sealed record AnswerOption(string Key, string Label);

public sealed record EqBandPrompt(int FrequencyHz, double GainDb, double Q);

public sealed record StemAudioRef(string Role, string Label, Guid AssetId);

public sealed record GeneratedQuestion(
    string Prompt,
    string CorrectAnswerKey,
    IReadOnlyList<AnswerOption> Options,
    EqBandPrompt? Eq,
    string? VariantSlug,
    Guid? PrimaryAssetId = null,
    string? PromptPayloadJson = null,
    string? TargetJson = null,
    bool HasDryAudio = false,
    IReadOnlyList<StemAudioRef>? Stems = null);
