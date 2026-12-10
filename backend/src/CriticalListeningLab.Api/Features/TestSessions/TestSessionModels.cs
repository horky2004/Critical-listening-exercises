using System.Text.Json;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Questions;

namespace CriticalListeningLab.Api.Features.TestSessions;

public sealed record SessionView(
    Guid SessionId,
    ModuleRef Module,
    SourceRef Source,
    LevelRef Level,
    int QuestionCount,
    int PassThreshold,
    int AnsweredCount,
    int CorrectSoFar,
    QuestionView? CurrentQuestion,
    SessionResultView? Result,
    IReadOnlyList<int>? FrequenciesHz);

public sealed record ModuleRef(string Slug, string Name);
public sealed record SourceRef(string Slug, string Name);
public sealed record LevelRef(
    Guid LevelId,
    string SegmentKey,
    int LevelNumber,
    string Title,
    ExerciseType ExerciseType = ExerciseType.EqFrequency);

public sealed record StemAudioView(string Role, string Label, string Url);

public sealed record QuestionView(
    int QuestionIndex,
    int QuestionCount,
    string Prompt,
    IReadOnlyList<AnswerOption> AnswerOptions,
    AudioView Audio,
    EqBandPrompt? Eq,
    ExerciseType ExerciseType = ExerciseType.EqFrequency,
    AudioView? DryAudio = null,
    IReadOnlyList<StemAudioView>? StemAudios = null,
    bool ReferenceLocked = false,
    JsonElement? PromptPayload = null,
    JsonElement? ClientDsp = null);

public sealed record AudioView(string Url, bool Loop);

public sealed record AnswerView(
    bool IsCorrect,
    string CorrectAnswerKey,
    int AnsweredCount,
    int CorrectSoFar,
    QuestionView? NextQuestion,
    SessionResultView? Result,
    JsonElement? Evaluation = null,
    JsonElement? CorrectTarget = null);

public sealed record SessionResultView(
    int CorrectAnswers,
    int QuestionCount,
    double ScorePercentage,
    bool Passed,
    bool IsFirstPass,
    IReadOnlyList<UnlockedLevelView> NewlyUnlockedLevels,
    AdaptiveEqSummary? AdaptiveEq = null,
    IReadOnlyList<UnlockedModuleView>? NewlyUnlockedModules = null);

public sealed record UnlockedModuleView(string Slug, string Name);

public sealed record UnlockedLevelView(
    Guid LevelId,
    string SegmentKey,
    int LevelNumber,
    string Title,
    string SourceSlug,
    string SourceName);

public sealed record QuestionPromptJson(
    string Prompt,
    IReadOnlyList<AnswerOption> AnswerOptions,
    EqBandPrompt? Eq,
    JsonElement? Payload = null,
    bool HasDryAudio = false,
    IReadOnlyList<StemAudioRef>? Stems = null);
