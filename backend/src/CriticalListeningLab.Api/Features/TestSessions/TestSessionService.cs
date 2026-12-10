using System.Text.Json;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Progression;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.Progress;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CriticalListeningLab.Api.Features.TestSessions;

public class TestSessionService(
    AppDbContext db,
    IModuleAccessService access,
    IProgressionService progression,
    QuestionGeneratorResolver generators,
    TimeProvider time,
    AnswerEvaluatorResolver? evaluators = null) : ITestSessionService
{
    private readonly AnswerEvaluatorResolver _evaluators = evaluators ?? new AnswerEvaluatorResolver(
    [
        new EqFrequencyEvaluator(),
        new EqFrequencyAndDirectionEvaluator(),
        new CompressionChoiceEvaluator(),
        new DelayTimeChoiceEvaluator(),
        new AdaptiveEqEvaluator()
    ]);

    public async Task<SessionView> StartAsync(
        Guid userId, string moduleSlug, string sourceSlug, Guid levelId, CancellationToken ct)
    {
        if (!await access.IsModuleAvailableAsync(userId, moduleSlug, ct))
        {
            throw new ForbiddenException("Modul nije dostupan.", "module-unavailable");
        }

        var source = await access.FindSourceAsync(moduleSlug, sourceSlug, ct)
                     ?? throw new NotFoundException("Audio izvor nije pronaden u tom modulu.");
        if (!await access.IsSourceAvailableAsync(userId, moduleSlug, sourceSlug, ct))
        {
            throw new ForbiddenException(
                "Izvor je dostupan nakon upoznavanja s frekvencijama.", "source-locked");
        }

        var level = await db.ExerciseLevels
            .Include(l => l.Segment)
            .ThenInclude(s => s.Module)
            .FirstOrDefaultAsync(l => l.Id == levelId, ct)
                    ?? throw new NotFoundException("Level nije pronaden.");

        if (level.Segment.ModuleId != source.ModuleId || !level.IsEnabled)
        {
            throw new NotFoundException("Level ne pripada navedenom modulu.");
        }

        if (level.Segment.Key == CatalogSeeder.IntroSegmentKey
            && !CatalogSeeder.FrequencyIntroAppliesTo(moduleSlug, sourceSlug))
        {
            throw new NotFoundException("Upoznavanje s frekvencijama postoji samo na ružičastom šumu.");
        }

        if (!await progression.IsUnlockedAsync(userId, source.Id, levelId, ct))
        {
            throw new ForbiddenException("Level jos nije otkljucan.", "level-locked");
        }

        var inProgress = await db.TestSessions
            .Where(s => s.UserId == userId
                        && s.AudioSourceId == source.Id
                        && s.ExerciseLevelId == levelId
                        && s.Status == TestSessionStatus.InProgress)
            .ToListAsync(ct);

        foreach (var existing in inProgress)
        {
            existing.Status = TestSessionStatus.Abandoned;
            existing.CompletedAt = time.GetUtcNow();
        }

        var sourceAssets = await db.AudioAssets
            .Where(a => a.AudioSourceId == source.Id && a.IsEnabled)
            .ToListAsync(ct);

        IReadOnlyList<AudioAsset>? assetPool = null;
        if (level.ExerciseType.IsExpanded())
        {
            assetPool = await db.AudioAssets.AsNoTracking()
                .Where(a => a.IsEnabled && (a.IsPoolEligible || a.AudioSourceId == source.Id))
                .ToListAsync(ct);
        }

        var seed = Random.Shared.Next();
        var generated = generators.For(level.ExerciseType).Generate(
            new QuestionGenerationContext(level, level.QuestionCount, new Random(seed), assetPool));

        var session = new TestSession
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            AudioSourceId = source.Id,
            ExerciseLevelId = level.Id,
            Status = TestSessionStatus.InProgress,
            StartedAt = time.GetUtcNow(),
            QuestionCount = level.QuestionCount,
            PassThreshold = level.PassThreshold,
            RandomSeed = seed
        };

        var index = 1;
        foreach (var question in generated)
        {
            session.Questions.Add(ToEntity(session.Id, index, question, sourceAssets));
            index++;
        }

        db.TestSessions.Add(session);
        await db.SaveChangesAsync(ct);

        return await GetAsync(userId, session.Id, ct);
    }

    public async Task<SessionView> GetAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var session = await LoadOwnedAsync(userId, sessionId, ct);
        return ToView(session, includeNewlyUnlocked: false, null);
    }

    public Task<AnswerView> AnswerAsync(
        Guid userId, Guid sessionId, int questionIndex, string answerKey, CancellationToken ct) =>
        AnswerAsync(userId, sessionId, questionIndex, answerKey, null, ct);

    public async Task<AnswerView> AnswerAsync(
        Guid userId,
        Guid sessionId,
        int questionIndex,
        string? answerKey,
        JsonElement? answerPayload,
        CancellationToken ct)
    {
        await using var transaction = await BeginTransactionIfPossibleAsync(ct);

        var session = await LoadOwnedAsync(userId, sessionId, ct);
        if (session.Status != TestSessionStatus.InProgress)
        {
            throw new ConflictException("Sesija vise nije u tijeku.");
        }

        var answeredCount = session.Questions.Count(q => q.IsCorrect is not null);
        if (questionIndex != answeredCount + 1)
        {
            throw new ConflictException("Odgovori moraju ici redom.");
        }

        var question = session.Questions.SingleOrDefault(q => q.QuestionIndex == questionIndex)
                       ?? throw new NotFoundException("Pitanje nije pronadeno.");

        if (question.IsCorrect is not null)
        {
            throw new ConflictException("Pitanje je vec odgovoreno.");
        }

        var evaluator = _evaluators.For(session.ExerciseLevel.ExerciseType);
        var evaluated = evaluator.Evaluate(new AnswerEvaluationContext(
            session.ExerciseLevel,
            question,
            answerKey,
            answerPayload));

        question.StudentAnswerKey = evaluated.NormalizedAnswerKey;
        question.StudentAnswerJson = evaluated.StudentAnswerJson;
        question.EvaluationJson = evaluated.EvaluationJson;
        question.IsCorrect = evaluated.IsCorrect;
        question.AnsweredAt = time.GetUtcNow();

        SessionResultView? result = null;
        var isLast = questionIndex == session.QuestionCount;

        if (!isLast && session.ExerciseLevel.ExerciseType == ExerciseType.AdaptiveEq)
        {
            var nextIndex = questionIndex + 1;
            if (session.Questions.All(q => q.QuestionIndex != nextIndex))
            {
                var adaptiveConfig = ExerciseConfig.ParseAdaptiveEq(session.ExerciseLevel.ConfigJson);
                var answeredTrials = ExtractAdaptiveTrials(session);
                var nextState = AdaptiveEqStaircase.EvaluateProgress(adaptiveConfig, answeredTrials);
                var previousKeys = session.Questions
                    .Where(q => q.IsCorrect is not null)
                    .OrderBy(q => q.QuestionIndex)
                    .Select(q => q.CorrectAnswerKey)
                    .ToList();
                var nextGenerated = AdaptiveEqGenerator.GenerateNext(
                    adaptiveConfig,
                    nextState,
                    previousKeys,
                    answeredTrials.Select(t => t.GainDb).ToList(),
                    new Random(HashCode.Combine(session.RandomSeed, nextIndex)));
                var nextEntity = ToEntity(session.Id, nextIndex, nextGenerated, session.AudioSource.Assets.ToList());
                session.Questions.Add(nextEntity);
                db.TestSessionQuestions.Add(nextEntity);
            }
        }

        if (isLast)
        {
            result = await FinalizeAsync(session, ct);
        }

        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        var next = isLast
            ? null
            : ToQuestionView(session, session.Questions.Single(q => q.QuestionIndex == questionIndex + 1));

        return new AnswerView(
            question.IsCorrect.Value,
            question.CorrectAnswerKey,
            session.Questions.Count(q => q.IsCorrect is not null),
            session.Questions.Count(q => q.IsCorrect == true),
            next,
            result,
            ParseOptionalJson(evaluated.EvaluationJson),
            ParseOptionalJson(evaluated.CorrectTargetJson));
    }

    public async Task LockReferenceAsync(
        Guid userId, Guid sessionId, int questionIndex, CancellationToken ct)
    {
        var session = await LoadOwnedAsync(userId, sessionId, ct);
        if (session.Status != TestSessionStatus.InProgress)
        {
            throw new ConflictException("Sesija vise nije u tijeku.");
        }

        if (session.ExerciseLevel.ExerciseType != ExerciseType.RoughMixMemory)
        {
            throw new BadRequestException("Zakljucavanje reference podrzano je samo za Rough Mix vjezbu.");
        }

        var answeredCount = session.Questions.Count(q => q.IsCorrect is not null);
        if (questionIndex != answeredCount + 1)
        {
            throw new ConflictException("Moguce je zakljucati samo trenutno pitanje.");
        }

        var question = session.Questions.SingleOrDefault(q => q.QuestionIndex == questionIndex)
                       ?? throw new NotFoundException("Pitanje nije pronadeno.");

        if (question.IsCorrect is not null)
        {
            throw new ConflictException("Pitanje je vec odgovoreno.");
        }

        if (question.ReferenceLockedAt is null)
        {
            question.ReferenceLockedAt = time.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task AbandonAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var session = await LoadOwnedAsync(userId, sessionId, ct);
        if (session.Status != TestSessionStatus.InProgress)
        {
            throw new ConflictException("Sesija vise nije u tijeku.");
        }

        session.Status = TestSessionStatus.Abandoned;
        session.CompletedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    private async Task<SessionResultView> FinalizeAsync(TestSession session, CancellationToken ct)
    {
        if (session.Status == TestSessionStatus.Completed)
        {
            return ToResult(session, isFirstPass: false, []);
        }

        var correct = session.Questions.Count(q => q.IsCorrect == true);
        var passed = ScoreRules.IsPassed(correct, session.PassThreshold);

        IReadOnlyDictionary<string, ModuleAvailabilityResult>? beforeModules = passed
            ? await access.GetAllModuleAvailabilitiesAsync(session.UserId, ct)
            : null;

        session.Status = TestSessionStatus.Completed;
        session.CompletedAt = time.GetUtcNow();
        session.CorrectAnswers = correct;
        session.Passed = passed;

        var progress = await progression.ApplyTestResultAsync(
            session.UserId, session.AudioSourceId, session.ExerciseLevelId, correct, ct,
            session.PassThreshold);

        var unlockedModules = await NewlyUnlockedModulesAsync(session.UserId, beforeModules, ct);

        var unlockedIds = progress.NewlyUnlockedLevels.Select(l => l.LevelId).ToList();
        var segmentKeys = await db.ExerciseLevels.AsNoTracking()
            .Where(l => unlockedIds.Contains(l.Id))
            .Select(l => new { l.Id, l.Segment.Key })
            .ToDictionaryAsync(l => l.Id, l => l.Key, ct);

        var unlocked = progress.NewlyUnlockedLevels
            .Select(l => new UnlockedLevelView(
                l.LevelId,
                segmentKeys.GetValueOrDefault(l.LevelId) ?? "",
                l.LevelNumber,
                l.Title,
                session.AudioSource.Slug,
                session.AudioSource.Name))
            .ToList();

        if (progress.IsFirstPass
            && passed
            && CatalogSeeder.FrequencyIntroAppliesTo(session.AudioSource.Module.Slug, session.AudioSource.Slug)
            && session.ExerciseLevel.Segment.Key == CatalogSeeder.IntroSegmentKey
            && session.ExerciseLevel.LevelNumber == 3)
        {
            unlocked.AddRange(await MusicalSourceStarterUnlocksAsync(ct));
        }

        return new SessionResultView(
            correct,
            session.QuestionCount,
            ScoreRules.Percentage(correct, session.QuestionCount),
            passed,
            progress.IsFirstPass,
            unlocked,
            BuildAdaptiveSummary(session),
            unlockedModules);
    }

    private async Task<IReadOnlyList<UnlockedModuleView>> NewlyUnlockedModulesAsync(
        Guid userId,
        IReadOnlyDictionary<string, ModuleAvailabilityResult>? beforeModules,
        CancellationToken ct)
    {
        if (beforeModules is null)
        {
            return [];
        }

        var afterModules = await access.GetAllModuleAvailabilitiesAsync(userId, ct);
        var newlyUnlockedSlugs = afterModules
            .Where(kv => kv.Value.IsAvailable
                         && (!beforeModules.TryGetValue(kv.Key, out var before) || !before.IsAvailable))
            .Select(kv => kv.Key)
            .ToList();

        if (newlyUnlockedSlugs.Count == 0)
        {
            return [];
        }

        return await db.Modules.AsNoTracking()
            .Where(m => newlyUnlockedSlugs.Contains(m.Slug))
            .OrderBy(m => m.SortOrder)
            .Select(m => new UnlockedModuleView(m.Slug, m.Name))
            .ToListAsync(ct);
    }

    private async Task<IReadOnlyList<UnlockedLevelView>> MusicalSourceStarterUnlocksAsync(CancellationToken ct)
    {
        var boost1Id = SeedIds.Level("eq", "boost", 1);
        var title = await db.ExerciseLevels.AsNoTracking()
            .Where(level => level.Id == boost1Id)
            .Select(level => level.Title)
            .SingleAsync(ct);

        var sources = await db.AudioSources.AsNoTracking()
            .Where(source =>
                source.ModuleId == SeedIds.Module("eq")
                && CatalogSeeder.MusicalEqSourceSlugs.Contains(source.Slug))
            .OrderBy(source => source.SortOrder)
            .Select(source => new { source.Slug, source.Name })
            .ToListAsync(ct);

        return sources
            .Select(source => new UnlockedLevelView(boost1Id, "boost", 1, title, source.Slug, source.Name))
            .ToList();
    }

    private async Task<TestSession> LoadOwnedAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var session = await db.TestSessions
            .Include(s => s.Questions)
            .Include(s => s.AudioSource)
            .ThenInclude(a => a.Module)
            .Include(s => s.AudioSource)
            .ThenInclude(a => a.Assets)
            .Include(s => s.ExerciseLevel)
            .ThenInclude(l => l.Segment)
            .ThenInclude(seg => seg.Module)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
        {
            throw new NotFoundException("Sesija nije pronadena.");
        }

        if (session.UserId != userId)
        {
            throw new ForbiddenException("Sesija nije tvoja.", "session-not-owned");
        }

        return session;
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfPossibleAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;

    private static TestSessionQuestion ToEntity(
        Guid sessionId, int index, GeneratedQuestion question, IReadOnlyList<AudioAsset> sourceAssets)
    {
        Guid? assetId = question.PrimaryAssetId;
        if (assetId is null && question.VariantSlug is not null)
        {
            assetId = sourceAssets.FirstOrDefault(a => a.VariantSlug == question.VariantSlug)?.Id
                      ?? throw new InvalidOperationException(
                          $"Nedostaje audio varijanta '{question.VariantSlug}'.");
        }

        JsonElement? payloadElement = ParseOptionalJson(question.PromptPayloadJson);

        return new TestSessionQuestion
        {
            Id = Guid.CreateVersion7(),
            TestSessionId = sessionId,
            QuestionIndex = index,
            PromptJson = JsonSerializer.Serialize(
                new QuestionPromptJson(
                    question.Prompt,
                    question.Options,
                    question.Eq,
                    payloadElement,
                    question.HasDryAudio,
                    question.Stems),
                ExerciseConfig.JsonOptions),
            CorrectAnswerKey = question.CorrectAnswerKey,
            TargetJson = question.TargetJson,
            AudioAssetId = assetId,
            AudioToken = Guid.NewGuid()
        };
    }

    private static SessionView ToView(
        TestSession session, bool includeNewlyUnlocked, IReadOnlyList<UnlockedLevelView>? newlyUnlocked)
    {
        var answered = session.Questions.Count(q => q.IsCorrect is not null);
        var correctSoFar = session.Questions.Count(q => q.IsCorrect == true);
        var current = session.Status == TestSessionStatus.InProgress
            ? session.Questions
                .Where(q => q.IsCorrect is null)
                .OrderBy(q => q.QuestionIndex)
                .Select(q => ToQuestionView(session, q))
                .FirstOrDefault()
            : null;

        SessionResultView? result = session.Status == TestSessionStatus.Completed
            ? ToResult(session, isFirstPass: false, includeNewlyUnlocked ? newlyUnlocked ?? [] : [])
            : null;

        return new SessionView(
            session.Id,
            new ModuleRef(session.AudioSource.Module.Slug, session.AudioSource.Module.Name),
            new SourceRef(session.AudioSource.Slug, session.AudioSource.Name),
            new LevelRef(
                session.ExerciseLevel.Id,
                session.ExerciseLevel.Segment.Key,
                session.ExerciseLevel.LevelNumber,
                session.ExerciseLevel.Title,
                session.ExerciseLevel.ExerciseType),
            session.QuestionCount,
            session.PassThreshold,
            answered,
            correctSoFar,
            current,
            result,
            EqFrequencies(session.ExerciseLevel));
    }

    private static IReadOnlyList<int>? EqFrequencies(ExerciseLevel level)
    {
        if (level.ExerciseType is ExerciseType.EqFrequency or ExerciseType.EqFrequencyAndDirection)
        {
            return ExerciseConfig.ParseEq(level.ConfigJson).FrequenciesHz
                .Distinct()
                .OrderBy(hz => hz)
                .ToList();
        }

        if (level.ExerciseType == ExerciseType.AdaptiveEq)
        {
            return ExerciseConfig.ParseAdaptiveEq(level.ConfigJson).FrequenciesHz
                .Distinct()
                .OrderBy(hz => hz)
                .ToList();
        }

        return null;
    }

    private static SessionResultView ToResult(
        TestSession session, bool isFirstPass, IReadOnlyList<UnlockedLevelView> newlyUnlocked) =>
        new(session.CorrectAnswers,
            session.QuestionCount,
            ScoreRules.Percentage(session.CorrectAnswers, session.QuestionCount),
            session.Passed,
            isFirstPass,
            newlyUnlocked,
            BuildAdaptiveSummary(session));

    internal static AdaptiveEqSummary? BuildAdaptiveSummary(TestSession session)
    {
        if (session.ExerciseLevel.ExerciseType != ExerciseType.AdaptiveEq)
        {
            return null;
        }

        var config = ExerciseConfig.ParseAdaptiveEq(session.ExerciseLevel.ConfigJson);
        return AdaptiveEqStaircase.ComputeSummary(config, ExtractAdaptiveTrials(session));
    }

    private static List<AdaptiveEqAnsweredTrial> ExtractAdaptiveTrials(TestSession session) =>
        session.Questions
            .Where(q => q.IsCorrect is not null)
            .OrderBy(q => q.QuestionIndex)
            .Select(q =>
            {
                var eq = DeserializePrompt(q.PromptJson).Eq
                         ?? throw new InvalidOperationException("AdaptiveEq pitanje nema EQ podatke.");
                return new AdaptiveEqAnsweredTrial(q.QuestionIndex, eq.FrequencyHz, eq.GainDb, q.IsCorrect!.Value);
            })
            .ToList();

    private static QuestionView ToQuestionView(TestSession session, TestSessionQuestion question)
    {
        var prompt = DeserializePrompt(question.PromptJson);
        var exerciseType = session.ExerciseLevel.ExerciseType;

        if (exerciseType == ExerciseType.AdaptiveEq)
        {
            return new QuestionView(
                question.QuestionIndex,
                session.QuestionCount,
                prompt.Prompt,
                prompt.AnswerOptions,
                new AudioView($"/api/audio/assets/{EqAssetId(session)}", true),
                prompt.Eq,
                ExerciseType: exerciseType,
                PromptPayload: prompt.Payload);
        }

        if (!exerciseType.IsExpanded())
        {
            var legacyAudio = prompt.Eq is not null
                ? new AudioView($"/api/audio/assets/{EqAssetId(session)}", true)
                : new AudioView($"/api/audio/questions/{question.AudioToken}", true);

            return new QuestionView(
                question.QuestionIndex,
                session.QuestionCount,
                prompt.Prompt,
                prompt.AnswerOptions,
                legacyAudio,
                prompt.Eq,
                exerciseType);
        }

        IReadOnlyList<StemAudioView>? stemAudios = prompt.Stems is { Count: > 0 }
            ? prompt.Stems.Select(s => new StemAudioView(s.Role, s.Label, $"/api/audio/assets/{s.AssetId}")).ToList()
            : null;

        // Klijentski DSP: sva prosirena pitanja ucitavaju cacheirane izvorne assete (/api/audio/assets/{id})
        // i dobivaju ciljne DSP parametre kroz ClientDsp kako bi prijelazi bili trenutni bez CPU opterecenja servera.
        var audioUrl = question.AudioAssetId is not null
            ? $"/api/audio/assets/{question.AudioAssetId}"
            : stemAudios is { Count: > 0 }
                ? stemAudios[0].Url
                : $"/api/audio/questions/{question.AudioToken}";

        var exposeClientDsp = exerciseType != ExerciseType.RoughMixMemory
                              || question.ReferenceLockedAt is null
                              || question.AnsweredAt is not null;

        return new QuestionView(
            question.QuestionIndex,
            session.QuestionCount,
            prompt.Prompt,
            prompt.AnswerOptions,
            new AudioView(audioUrl, true),
            Eq: null,
            ExerciseType: exerciseType,
            DryAudio: null,
            StemAudios: stemAudios,
            ReferenceLocked: question.ReferenceLockedAt is not null,
            PromptPayload: prompt.Payload,
            ClientDsp: exposeClientDsp ? ParseOptionalJson(question.TargetJson) : null);
    }

    private static Guid EqAssetId(TestSession session)
    {
        var full = session.AudioSource.Assets.FirstOrDefault(a => a.VariantSlug == "full");
        return full?.Id ?? session.AudioSource.Assets.First().Id;
    }

    private static QuestionPromptJson DeserializePrompt(string json) =>
        JsonSerializer.Deserialize<QuestionPromptJson>(json, ExerciseConfig.JsonOptions)
        ?? throw new InvalidOperationException("PromptJson nije valjan.");

    private static JsonElement? ParseOptionalJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
