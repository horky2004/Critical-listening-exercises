using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Domain.Progression;
using CriticalListeningLab.Api.Features.Progress;
using CriticalListeningLab.Api.Features.TestSessions;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Features.Modules;

public class CatalogService(
    AppDbContext db,
    IModuleAccessService access,
    IProgressionService progression) : ICatalogService
{
    public async Task<ModuleListResponse> ListModulesAsync(Guid userId, CancellationToken ct)
    {
        var modules = await LoadModulesAsync(ct);
        var passed = await LoadPassedCountsAsync(userId, ct);
        var availabilities = await access.GetAllModuleAvailabilitiesAsync(userId, ct);
        var items = new List<ModuleListItem>(modules.Count);

        foreach (var module in modules)
        {
            var availability = availabilities.TryGetValue(module.Slug, out var result)
                ? result
                : new ModuleAvailabilityResult(false, "NotEnabledGlobally", []);
            items.Add(ToListItem(module, passed, availability));
        }

        return new ModuleListResponse(items);
    }

    public async Task<ModuleListItem> GetModuleAsync(Guid userId, string moduleSlug, CancellationToken ct)
    {
        var module = await RequireModuleAsync(moduleSlug, ct);
        var passed = await LoadPassedCountsAsync(userId, ct);
        var availability = await access.GetModuleAvailabilityAsync(userId, module.Slug, ct);
        return ToListItem(module, passed, availability);
    }

    public async Task<SourceListResponse> ListSourcesAsync(Guid userId, string moduleSlug, CancellationToken ct)
    {
        var module = await RequireAvailableModuleAsync(userId, moduleSlug, ct);
        var passed = await LoadPassedCountsAsync(userId, ct);
        var levelCount = ClassicLevelCount(module);
        var sources = new List<SourceListItem>();
        foreach (var source in module.AudioSources.Where(s => s.IsEnabled).OrderBy(s => s.SortOrder))
        {
            var available = await access.IsSourceAvailableAsync(userId, moduleSlug, source.Slug, ct);
            var hasPractice = module.Slug is "eq" or "compression";
            sources.Add(new SourceListItem(
                source.Slug,
                source.Name,
                passed.GetValueOrDefault(source.Id),
                levelCount,
                HasPracticeMode: hasPractice,
                available,
                available ? null : "IntroRequired"));
        }

        return new SourceListResponse(new ModuleRef(module.Slug, module.Name), sources);
    }

    public async Task<TreeResponse> GetTreeAsync(
        Guid userId, string moduleSlug, string sourceSlug, CancellationToken ct)
    {
        var module = await RequireAvailableModuleAsync(userId, moduleSlug, ct);
        var source = await RequireAvailableSourceAsync(userId, module, moduleSlug, sourceSlug, ct);

        var tree = await progression.GetTreeStateAsync(userId, source.Id, ct);
        var classic = tree.Segments.Where(segment => CatalogSeeder.IsClassicSegment(segment.Key)).ToList();
        var classicIds = classic.SelectMany(segment => segment.Levels).Select(level => level.LevelId).ToHashSet();
        var byId = tree.Segments.SelectMany(segment => segment.Levels).ToDictionary(level => level.LevelId);

        var adaptiveBestByLevel = module.Slug == "adaptive-eq"
            ? await LoadAdaptiveBestThresholdsAsync(userId, source.Id, ct)
            : new Dictionary<Guid, (double? BestDb, string? Status)>();

        var segments = classic
            .Select(segment => new TreeSegment(
                segment.Key,
                segment.Name,
                segment.Levels.Select(level =>
                {
                    adaptiveBestByLevel.TryGetValue(level.LevelId, out var adaptiveBest);
                    return new TreeLevel(
                        level.LevelId,
                        level.LevelNumber,
                        level.Title,
                        level.Status,
                        level.BestScore,
                        level.BestScorePercentage,
                        level.QuestionCount,
                        level.PassThreshold,
                        level.AttemptCount,
                        level.FirstPassedAt,
                        VisibleRequiredLevelIds(level, classicIds, byId),
                        adaptiveBest.BestDb,
                        adaptiveBest.Status);
                }).ToList()))
            .ToList();

        return new TreeResponse(
            new ModuleRef(module.Slug, module.Name),
            new SourceRef(source.Slug, source.Name),
            segments);
    }

    private async Task<Dictionary<Guid, (double? BestDb, string? Status)>> LoadAdaptiveBestThresholdsAsync(
        Guid userId, Guid sourceId, CancellationToken ct)
    {
        var completedSessions = await db.TestSessions.AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.ExerciseLevel)
            .Include(s => s.Questions)
            .Where(s => s.UserId == userId
                        && s.AudioSourceId == sourceId
                        && s.Status == TestSessionStatus.Completed
                        && s.ExerciseLevel.ExerciseType == ExerciseType.AdaptiveEq)
            .ToListAsync(ct);

        var bestByLevel = new Dictionary<Guid, (double? BestDb, string? Status)>();
        foreach (var group in completedSessions.GroupBy(s => s.ExerciseLevelId))
        {
            double? bestDb = null;
            string? bestStatus = null;

            foreach (var session in group)
            {
                var summary = TestSessionService.BuildAdaptiveSummary(session);
                if (summary is null) continue;

                if (summary.ReliableThresholdDb is { } dbVal)
                {
                    if (bestDb is null || dbVal < bestDb.Value || (dbVal == bestDb.Value && summary.ThresholdStatus == "floor"))
                    {
                        bestDb = dbVal;
                        bestStatus = summary.ThresholdStatus;
                    }
                }
                else if (bestDb is null && bestStatus is null)
                {
                    bestStatus = summary.ThresholdStatus;
                }
            }

            bestByLevel[group.Key] = (bestDb, bestStatus);
        }

        return bestByLevel;
    }

    public async Task<AdaptiveEqLeaderboardResponse> GetAdaptiveEqLeaderboardAsync(Guid userId, CancellationToken ct)
    {
        var module = await RequireAvailableModuleAsync(userId, "adaptive-eq", ct);

        var currentUser = await db.Users.AsNoTracking()
            .Include(u => u.Cohort)
            .FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Korisnik nije pronaden.");

        Cohort? cohort = currentUser.Role == UserRole.Admin
            ? await db.Cohorts.AsNoTracking().FirstOrDefaultAsync(c => c.IsActive, ct)
            : currentUser.Cohort;

        var categoryDefs = module.Segments
            .OrderBy(s => s.SortOrder)
            .Select(s => new
            {
                s.Key,
                Title = s.Levels.OrderBy(l => l.LevelNumber).Select(l => l.Title).FirstOrDefault() ?? s.Name
            })
            .ToList();

        if (cohort is null)
        {
            return new AdaptiveEqLeaderboardResponse(
                CohortName: null,
                CurrentUserOptedIn: currentUser.ShowOnLeaderboard,
                Categories: categoryDefs
                    .Select(c => new AdaptiveEqCategoryLeaderboard(c.Key, c.Title, 0, [], null))
                    .ToList());
        }

        var completedSessions = await db.TestSessions.AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.User)
            .Include(s => s.ExerciseLevel)
            .ThenInclude(l => l.Segment)
            .Include(s => s.Questions)
            .Where(s => s.User.Role == UserRole.Student
                        && s.User.CohortId == cohort.Id
                        && s.Status == TestSessionStatus.Completed
                        && s.ExerciseLevel.ExerciseType == ExerciseType.AdaptiveEq)
            .ToListAsync(ct);

        var candidates = new List<AdaptiveCandidate>();
        foreach (var session in completedSessions)
        {
            var summary = TestSessionService.BuildAdaptiveSummary(session);
            if (summary is null
                || summary.ReliableThresholdDb is null
                || summary.ThresholdStatus is not ("converged" or "floor"))
            {
                continue;
            }

            candidates.Add(new AdaptiveCandidate(
                session.UserId,
                session.User.DisplayName,
                session.User.ShowOnLeaderboard,
                session.ExerciseLevel.Segment.Key,
                summary.ReliableThresholdDb.Value,
                summary.ThresholdStatus,
                session.CorrectAnswers,
                session.QuestionCount,
                session.CompletedAt ?? session.StartedAt));
        }

        var categories = new List<AdaptiveEqCategoryLeaderboard>(categoryDefs.Count);
        foreach (var cat in categoryDefs)
        {
            // Jedan najbolji pouzdani rezultat po studentu (niži prag dB -> više točnih -> raniji datum).
            var bestPerStudent = candidates
                .Where(c => c.SegmentKey == cat.Key)
                .GroupBy(c => c.UserId)
                .Select(g => g
                    .OrderBy(c => c.ThresholdDb)
                    .ThenByDescending(c => c.CorrectAnswers)
                    .ThenBy(c => c.CompletedAt)
                    .First())
                .ToList();

            var rankedVisible = bestPerStudent
                .Where(c => c.ShowOnLeaderboard)
                .OrderBy(c => c.ThresholdDb)
                .ThenByDescending(c => c.CorrectAnswers)
                .ThenBy(c => c.CompletedAt)
                .ToList();

            var top5 = rankedVisible
                .Take(5)
                .Select((entry, index) => new AdaptiveEqLeaderboardEntry(
                    Rank: index + 1,
                    entry.DisplayName,
                    entry.ThresholdDb,
                    entry.ThresholdStatus,
                    entry.CorrectAnswers,
                    entry.QuestionCount,
                    entry.CompletedAt,
                    IsCurrentUser: entry.UserId == userId))
                .ToList();

            AdaptiveEqCurrentUserStanding? standing = null;
            var ownBest = bestPerStudent.FirstOrDefault(c => c.UserId == userId);
            if (ownBest is not null)
            {
                if (ownBest.ShowOnLeaderboard)
                {
                    var rank = rankedVisible.FindIndex(c => c.UserId == userId) + 1;
                    standing = new AdaptiveEqCurrentUserStanding(
                        Rank: rank,
                        ownBest.ThresholdDb,
                        ownBest.ThresholdStatus,
                        ownBest.CorrectAnswers,
                        ownBest.QuestionCount,
                        IsInTop5: rank <= 5,
                        IsHiddenByOptOut: false);
                }
                else
                {
                    standing = new AdaptiveEqCurrentUserStanding(
                        Rank: null,
                        ownBest.ThresholdDb,
                        ownBest.ThresholdStatus,
                        ownBest.CorrectAnswers,
                        ownBest.QuestionCount,
                        IsInTop5: false,
                        IsHiddenByOptOut: true);
                }
            }

            categories.Add(new AdaptiveEqCategoryLeaderboard(
                cat.Key,
                cat.Title,
                rankedVisible.Count,
                top5,
                standing));
        }

        return new AdaptiveEqLeaderboardResponse(cohort.Name, currentUser.ShowOnLeaderboard, categories);
    }

    private sealed record AdaptiveCandidate(
        Guid UserId,
        string DisplayName,
        bool ShowOnLeaderboard,
        string SegmentKey,
        double ThresholdDb,
        string ThresholdStatus,
        int CorrectAnswers,
        int QuestionCount,
        DateTimeOffset CompletedAt);

    public async Task<PracticeResponse> GetPracticeAsync(
        Guid userId, string moduleSlug, string sourceSlug, CancellationToken ct)
    {
        var module = await RequireAvailableModuleAsync(userId, moduleSlug, ct);
        var listed = await RequireAvailableSourceAsync(userId, module, moduleSlug, sourceSlug, ct);
        var source = await db.AudioSources
            .Include(s => s.Assets)
            .FirstAsync(s => s.Id == listed.Id, ct);

        var moduleRef = new ModuleRef(module.Slug, module.Name);
        var sourceRef = new SourceRef(source.Slug, source.Name);

        if (module.Slug == "eq")
        {
            return EqPractice(moduleRef, sourceRef, module, source);
        }

        if (module.Slug == "compression")
        {
            return CompressionPractice(moduleRef, sourceRef, module, source);
        }

        return new PracticeResponse(
            moduleRef, sourceRef, "none",
            Audio: null, FrequenciesHz: null, GainsDb: null, Q: null, Variants: null);
    }

    public async Task<PreviewResponse> GetPreviewAsync(
        Guid userId, string moduleSlug, string sourceSlug, Guid levelId, CancellationToken ct)
    {
        var module = await RequireAvailableModuleAsync(userId, moduleSlug, ct);
        var listed = await RequireAvailableSourceAsync(userId, module, moduleSlug, sourceSlug, ct);
        var source = await db.AudioSources
            .Include(s => s.Assets)
            .FirstAsync(s => s.Id == listed.Id, ct);

        var pair = module.Segments
            .SelectMany(segment => segment.Levels.Select(level => (segment, level)))
            .FirstOrDefault(item => item.level.Id == levelId && item.level.IsEnabled);
        if (pair.level is null)
        {
            throw new NotFoundException("Level nije pronaden.");
        }

        if (!await progression.IsUnlockedAsync(userId, source.Id, levelId, ct))
        {
            throw new ForbiddenException("Level jos nije otkljucan.", "level-locked");
        }

        var levelRef = new LevelPreviewRef(
            pair.level.Id, pair.segment.Key, pair.level.LevelNumber, pair.level.Title);
        var moduleRef = new ModuleRef(module.Slug, module.Name);
        var sourceRef = new SourceRef(source.Slug, source.Name);

        if (pair.level.ExerciseType is ExerciseType.EqFrequency or ExerciseType.EqFrequencyAndDirection)
        {
            return EqLevelPreview(moduleRef, sourceRef, levelRef, pair.level, source);
        }

        if (pair.level.ExerciseType == ExerciseType.AdaptiveEq)
        {
            return AdaptiveEqLevelPreview(moduleRef, sourceRef, levelRef, pair.level, source);
        }

        if (pair.level.ExerciseType == ExerciseType.CompressionChoice)
        {
            return CompressionLevelPreview(moduleRef, sourceRef, levelRef, pair.level, source);
        }

        return ExpandedLevelPreview(moduleRef, sourceRef, levelRef, pair.level);
    }

    public async Task<IntroResponse> GetIntroAsync(
        Guid userId, string moduleSlug, string sourceSlug, CancellationToken ct)
    {
        if (!CatalogSeeder.FrequencyIntroAppliesTo(moduleSlug, sourceSlug))
        {
            throw new NotFoundException("Upoznavanje s frekvencijama postoji samo na ružičastom šumu.");
        }

        var module = await RequireAvailableModuleAsync(userId, moduleSlug, ct);
        var listed = await RequireAvailableSourceAsync(userId, module, moduleSlug, sourceSlug, ct);
        var source = await db.AudioSources
            .Include(s => s.Assets)
            .FirstAsync(s => s.Id == listed.Id, ct);
        var asset = source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == "full")
                    ?? throw new NotFoundException("EQ izvor nema audio asset.");

        var tree = await progression.GetTreeStateAsync(userId, source.Id, ct);
        var intro = tree.Segments.SingleOrDefault(s => s.Key == CatalogSeeder.IntroSegmentKey)
                    ?? throw new NotFoundException("Uvodni segment nije pronaden.");
        var boost = tree.Segments.Single(s => s.Key == "boost");

        IntroQuiz Quiz(int number, string key)
        {
            var level = intro.Levels.Single(item => item.LevelNumber == number);
            var config = ExerciseConfig.ParseEq(
                module.Segments.SelectMany(s => s.Levels).Single(l => l.Id == level.LevelId).ConfigJson);
            return new IntroQuiz(key, level.LevelId, level.Title, level.Status, config.FrequenciesHz);
        }

        return new IntroResponse(
            new ModuleRef(module.Slug, module.Name),
            new SourceRef(source.Slug, source.Name),
            new PracticeAudio(asset.Id, $"/api/audio/assets/{asset.Id}", asset.DurationMs, asset.MimeType),
            ExerciseLimits.DefaultQ,
            [Quiz(1, "a1"), Quiz(2, "a2"), Quiz(3, "b")],
            boost.Levels.Single(l => l.LevelNumber == 1).Status,
            boost.Levels.Single(l => l.LevelNumber == 2).Status);
    }

    private async Task<Module> RequireModuleAsync(string moduleSlug, CancellationToken ct) =>
        await db.Modules
            .AsSplitQuery()
            .Include(m => m.AudioSources)
            .Include(m => m.Segments)
            .ThenInclude(s => s.Levels)
            .FirstOrDefaultAsync(m => m.Slug == moduleSlug, ct)
        ?? throw new NotFoundException("Modul nije pronaden.");

    private async Task<Module> RequireAvailableModuleAsync(
        Guid userId, string moduleSlug, CancellationToken ct)
    {
        var module = await RequireModuleAsync(moduleSlug, ct);
        if (!await access.IsModuleAvailableAsync(userId, moduleSlug, ct))
        {
            throw new ForbiddenException("Modul nije dostupan.", "module-unavailable");
        }

        return module;
    }

    private async Task<AudioSource> RequireAvailableSourceAsync(
        Guid userId, Module module, string moduleSlug, string sourceSlug, CancellationToken ct)
    {
        var source = module.AudioSources.FirstOrDefault(s => s.Slug == sourceSlug && s.IsEnabled)
                     ?? throw new NotFoundException("Audio izvor nije pronaden u tom modulu.");
        if (!await access.IsSourceAvailableAsync(userId, moduleSlug, sourceSlug, ct))
        {
            throw new ForbiddenException(
                "Izvor je dostupan nakon upoznavanja s frekvencijama.", "source-locked");
        }

        return source;
    }

    private async Task<IReadOnlyList<Module>> LoadModulesAsync(CancellationToken ct) =>
        await db.Modules
            .AsSplitQuery()
            .Include(m => m.AudioSources)
            .Include(m => m.Segments)
            .ThenInclude(s => s.Levels)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(ct);

    private async Task<Dictionary<Guid, int>> LoadPassedCountsAsync(Guid userId, CancellationToken ct)
    {
        var introSegmentId = SeedIds.Segment("eq", CatalogSeeder.IntroSegmentKey);
        var introLevelIds = await db.ExerciseLevels.AsNoTracking()
            .Where(l => l.SegmentId == introSegmentId)
            .Select(l => l.Id)
            .ToListAsync(ct);
        var intro = introLevelIds.ToHashSet();

        var rows = await db.StudentProgress.AsNoTracking()
            .Where(p => p.UserId == userId && p.IsPassed)
            .Select(p => new { p.AudioSourceId, p.ExerciseLevelId })
            .ToListAsync(ct);

        return rows
            .Where(p => !intro.Contains(p.ExerciseLevelId))
            .GroupBy(p => p.AudioSourceId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private static ModuleListItem ToListItem(
        Module module, IReadOnlyDictionary<Guid, int> passed, ModuleAvailabilityResult availability)
    {
        var sources = module.AudioSources.Where(s => s.IsEnabled).ToList();
        var levelCount = ClassicLevelCount(module);
        var completed = sources.Sum(s => passed.GetValueOrDefault(s.Id));

        return new ModuleListItem(
            module.Slug,
            module.Name,
            module.Description,
            availability.IsAvailable,
            availability.UnavailableReason,
            sources.Count,
            levelCount,
            completed,
            levelCount * sources.Count,
            availability.Prerequisites);
    }

    private static PracticeResponse EqPractice(
        ModuleRef moduleRef, SourceRef sourceRef, Module module, AudioSource source)
    {
        var asset = source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == "full")
                    ?? throw new NotFoundException("EQ izvor nema audio asset.");

        var configs = module.Segments
            .SelectMany(s => s.Levels)
            .Where(l => l.IsEnabled
                        && (l.ExerciseType == ExerciseType.EqFrequency
                            || l.ExerciseType == ExerciseType.EqFrequencyAndDirection))
            .Select(l => ExerciseConfig.ParseEq(l.ConfigJson))
            .ToList();

        var frequencies = configs.SelectMany(c => c.FrequenciesHz).Distinct().OrderBy(f => f).ToList();
        var gains = configs.SelectMany(c => c.GainsDb).Distinct().OrderByDescending(g => g).ToList();
        var q = configs.Select(c => c.Q).DefaultIfEmpty(ExerciseLimits.DefaultQ).First();

        return new PracticeResponse(
            moduleRef,
            sourceRef,
            "eqBand",
            new PracticeAudio(asset.Id, $"/api/audio/assets/{asset.Id}", asset.DurationMs, asset.MimeType),
            frequencies,
            gains,
            q,
            Variants: null);
    }

    private static int ClassicLevelCount(Module module) =>
        module.Segments
            .Where(s => CatalogSeeder.IsClassicSegment(s.Key))
            .SelectMany(s => s.Levels)
            .Count(l => l.IsEnabled);

    private static PracticeResponse CompressionPractice(
        ModuleRef moduleRef, SourceRef sourceRef, Module module, AudioSource source)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var level in module.Segments.SelectMany(s => s.Levels).Where(l => l.IsEnabled))
        {
            if (level.ExerciseType != ExerciseType.CompressionChoice)
            {
                continue;
            }

            foreach (var option in ExerciseConfig.ParseCompression(level.ConfigJson).Options)
            {
                foreach (var variant in option.Variants)
                {
                    if (option.Key == variant || !labels.ContainsKey(variant))
                    {
                        labels[variant] = option.Label;
                    }
                }
            }
        }

        var variants = CatalogSeeder.CompressionVariantOrder
            .Select(slug => source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == slug))
            .Where(a => a is not null)
            .Select(a => new PracticeVariant(
                a!.VariantSlug,
                labels.GetValueOrDefault(a.VariantSlug) ?? a.VariantSlug,
                $"/api/audio/assets/{a.Id}",
                a.DurationMs,
                a.MimeType))
            .ToList();

        return new PracticeResponse(
            moduleRef, sourceRef, "compressionVariants",
            Audio: null, FrequenciesHz: null, GainsDb: null, Q: null, variants);
    }

    private static IReadOnlyList<Guid> VisibleRequiredLevelIds(
        LevelState level, HashSet<Guid> classicIds, IReadOnlyDictionary<Guid, LevelState> byId)
    {
        var seen = new HashSet<Guid>();
        var result = new List<Guid>();

        void Walk(Guid id)
        {
            if (!byId.TryGetValue(id, out var node))
            {
                return;
            }

            if (classicIds.Contains(id))
            {
                if (seen.Add(id))
                {
                    result.Add(id);
                }

                return;
            }

            foreach (var parent in node.RequiredLevelIds)
            {
                Walk(parent);
            }
        }

        foreach (var id in level.RequiredLevelIds)
        {
            Walk(id);
        }

        return result;
    }

    private static PreviewResponse EqLevelPreview(
        ModuleRef moduleRef, SourceRef sourceRef, LevelPreviewRef levelRef,
        ExerciseLevel level, AudioSource source)
    {
        var asset = source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == "full")
                    ?? throw new NotFoundException("EQ izvor nema audio asset.");
        var config = ExerciseConfig.ParseEq(level.ConfigJson);

        return new PreviewResponse(
            moduleRef,
            sourceRef,
            levelRef,
            "eqBand",
            new PracticeAudio(asset.Id, $"/api/audio/assets/{asset.Id}", asset.DurationMs, asset.MimeType),
            config.FrequenciesHz.OrderBy(f => f).ToList(),
            config.GainsDb.OrderByDescending(g => g).ToList(),
            config.Q,
            Variants: null);
    }

    private static PreviewResponse AdaptiveEqLevelPreview(
        ModuleRef moduleRef, SourceRef sourceRef, LevelPreviewRef levelRef,
        ExerciseLevel level, AudioSource source)
    {
        var asset = source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == "full")
                    ?? throw new NotFoundException("EQ izvor nema audio asset.");
        var config = ExerciseConfig.ParseAdaptiveEq(level.ConfigJson);
        var startDb = (int)Math.Round(config.GainLadderDb[0]);
        IReadOnlyList<int> gains = config.Direction switch
        {
            AdaptiveEqDirections.Boost => [startDb],
            AdaptiveEqDirections.Cut => [-startDb],
            _ => [startDb, -startDb]
        };

        var startLabel = config.Direction switch
        {
            AdaptiveEqDirections.Boost => $"+{startDb} dB",
            AdaptiveEqDirections.Cut => $"-{startDb} dB",
            _ => $"±{startDb} dB"
        };

        var summary =
            $"Počinje na {startLabel} — težina se dinamički prilagođava tvom uhu kroz {level.QuestionCount} pokušaja. " +
            "2 točna odgovora zaredom smanjuju dB (teže), a 1 netočan odgovor povećava dB (lakše). " +
            "Cilj je detektirati što manju promjenu; na kraju se izračunava najmanja EQ promjena koju pouzdano čuješ.";

        return new PreviewResponse(
            moduleRef,
            sourceRef,
            levelRef,
            "eqBand",
            new PracticeAudio(asset.Id, $"/api/audio/assets/{asset.Id}", asset.DurationMs, asset.MimeType),
            config.FrequenciesHz.OrderBy(f => f).ToList(),
            gains,
            config.Q,
            Variants: null,
            Briefing: new LevelBriefing(
                level.ExerciseType,
                level.QuestionCount,
                level.PassThreshold,
                summary));
    }

    private static PreviewResponse CompressionLevelPreview(
        ModuleRef moduleRef, SourceRef sourceRef, LevelPreviewRef levelRef,
        ExerciseLevel level, AudioSource source)
    {
        var config = ExerciseConfig.ParseCompression(level.ConfigJson);
        var variants = config.Options
            .Select(option =>
            {
                var slug = option.Variants[0];
                var asset = source.Assets.FirstOrDefault(a => a.IsEnabled && a.VariantSlug == slug)
                            ?? throw new NotFoundException($"Nedostaje audio varijanta '{slug}'.");
                return new PracticeVariant(
                    slug,
                    option.Label,
                    $"/api/audio/assets/{asset.Id}",
                    asset.DurationMs,
                    asset.MimeType);
            })
            .ToList();

        return new PreviewResponse(
            moduleRef, sourceRef, levelRef, "compressionVariants",
            Audio: null, FrequenciesHz: null, GainsDb: null, Q: null, variants);
    }

    private static PreviewResponse ExpandedLevelPreview(
        ModuleRef moduleRef, SourceRef sourceRef, LevelPreviewRef levelRef, ExerciseLevel level)
    {
        var summary = level.ExerciseType switch
        {
            ExerciseType.EqBoostFrequency =>
                "Usporedi izvorni i procesirani zvuk pa na logaritamskoj frekvencijskoj skali (20 Hz – 20 kHz) pronađi frekvenciju pojačanja (boost).",
            ExerciseType.EqCutFrequency =>
                "Usporedi izvorni i procesirani zvuk pa na logaritamskoj frekvencijskoj skali (20 Hz – 20 kHz) pronađi frekvenciju gušenja (cut).",
            ExerciseType.StereoPan =>
                "Poslušaj poziciju signala u stereo polju i procijeni položaj od -100 (lijevo) do +100 (desno).",
            ExerciseType.GainDifference =>
                "Usporedi izvorni i procesirani signal i procijeni promjenu glasnoće u rasponu od -12 dB do +12 dB.",
            ExerciseType.EqMatch =>
                "Postavi EQ kako bi što vjernije rekreirao frekvencijsku karakteristiku procesiranog zvuka.",
            ExerciseType.DelayTimeChoice =>
                "Poslušaj zvuk s delay efektom (uz mogućnost usporedbe s izvornim) i odaberi točno vrijeme kašnjenja.",
            ExerciseType.CompressionMatch =>
                "Postavi otključane parametre kompresora kako bi ga rekreirao ciljani kompresirani zvuk.",
            ExerciseType.RoughMixMemory =>
                "Poslušaj i zapamti balans kanala u referentnom miksu, zatim zaključaj referencu i po sjećanju rekreiraj točne pozicije fadera po kanalima.",
            _ => "Riješi zadatak kritičkog slušanja."
        };

        return new PreviewResponse(
            moduleRef,
            sourceRef,
            levelRef,
            "briefing",
            Audio: null,
            FrequenciesHz: null,
            GainsDb: null,
            Q: null,
            Variants: null,
            Briefing: new LevelBriefing(
                level.ExerciseType,
                level.QuestionCount,
                level.PassThreshold,
                summary));
    }
}
