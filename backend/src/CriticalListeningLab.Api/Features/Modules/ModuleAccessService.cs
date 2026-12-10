using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Features.Modules;

/// <summary>
/// Određuje efektivnu dostupnost modula kroz dva odvojena sloja:
/// 1) Nastavnička dostupnost: globalna uključenost + cohort override (+ nadređeni modul, npr. kompresija za parametre kompresora).
/// 2) Vođena studentska progresija: preduvjeti po modulu kada je za generaciju uključena vođena progresija.
/// Admin uvijek zaobilazi cohort override i studentske preduvjete. Gašenje nikad ne briše napredak.
/// </summary>
public class ModuleAccessService(AppDbContext db) : IModuleAccessService
{
    public async Task<bool> IsModuleAvailableAsync(Guid userId, string moduleSlug, CancellationToken ct) =>
        (await GetModuleAvailabilityAsync(userId, moduleSlug, ct)).IsAvailable;

    public async Task<ModuleAvailabilityResult> GetModuleAvailabilityAsync(
        Guid userId, string moduleSlug, CancellationToken ct)
    {
        var all = await GetAllModuleAvailabilitiesAsync(userId, ct);
        return all.TryGetValue(moduleSlug, out var result)
            ? result
            : new ModuleAvailabilityResult(false, "NotEnabledGlobally", []);
    }

    public async Task<IReadOnlyDictionary<string, ModuleAvailabilityResult>> GetAllModuleAvailabilitiesAsync(
        Guid userId, CancellationToken ct)
    {
        var modules = await db.Modules.AsNoTracking().ToListAsync(ct);
        var bySlug = modules.ToDictionary(m => m.Slug, StringComparer.Ordinal);

        var user = await db.Users.AsNoTracking()
            .Include(u => u.Cohort)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
        {
            return modules.ToDictionary(
                m => m.Slug,
                _ => new ModuleAvailabilityResult(false, "NotEnabledGlobally", []),
                StringComparer.Ordinal);
        }

        Dictionary<Guid, bool> cohortOverrides = [];
        if (user.CohortId is { } cohortId)
        {
            cohortOverrides = await db.CohortModuleAvailabilities.AsNoTracking()
                .Where(a => a.CohortId == cohortId)
                .ToDictionaryAsync(a => a.ModuleId, a => a.IsEnabled, ct);
        }

        var enforceProgression = user.Role != UserRole.Admin
                                 && (user.Cohort?.GuidedProgressionEnabled ?? true);

        HashSet<(Guid AudioSourceId, Guid ExerciseLevelId)> passed = [];
        if (enforceProgression)
        {
            var rows = await db.StudentProgress.AsNoTracking()
                .Where(p => p.UserId == userId && p.IsPassed)
                .Select(p => new { p.AudioSourceId, p.ExerciseLevelId })
                .ToListAsync(ct);

            passed = rows.Select(r => (r.AudioSourceId, r.ExerciseLevelId)).ToHashSet();
        }

        var results = new Dictionary<string, ModuleAvailabilityResult>(modules.Count, StringComparer.Ordinal);
        foreach (var module in modules)
        {
            results[module.Slug] = EvaluateModule(
                module, bySlug, user, cohortOverrides, enforceProgression, passed);
        }

        return results;
    }

    public async Task<bool> IsSourceAvailableAsync(
        Guid userId, string moduleSlug, string sourceSlug, CancellationToken ct)
    {
        if (!CatalogSeeder.IsMusicalEqSource(moduleSlug, sourceSlug))
        {
            return true;
        }

        var pinkNoiseId = SeedIds.Source("eq", CatalogSeeder.StarterEqSourceSlug);
        var introDone = SeedIds.Level("eq", CatalogSeeder.IntroSegmentKey, 3);
        if (await db.StudentProgress.AsNoTracking().AnyAsync(
                p => p.UserId == userId
                     && p.AudioSourceId == pinkNoiseId
                     && p.ExerciseLevelId == introDone
                     && p.IsPassed,
                ct))
        {
            return true;
        }

        var sourceId = SeedIds.Source(moduleSlug, sourceSlug);
        return await db.StudentProgress.AsNoTracking()
            .AnyAsync(p => p.UserId == userId && p.AudioSourceId == sourceId, ct);
    }

    public Task<AudioSource?> FindSourceAsync(
        string moduleSlug, string sourceSlug, CancellationToken ct) =>
        db.AudioSources.AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.Slug == sourceSlug && s.Module.Slug == moduleSlug && s.IsEnabled, ct);

    private static ModuleAvailabilityResult EvaluateModule(
        Module module,
        IReadOnlyDictionary<string, Module> modulesBySlug,
        User user,
        IReadOnlyDictionary<Guid, bool> cohortOverrides,
        bool enforceProgression,
        IReadOnlySet<(Guid AudioSourceId, Guid ExerciseLevelId)> passed)
    {
        // Sloj 1: Nastavnička dostupnost (globalno + cohort override + nadređeni modul).
        var linkedSlug = ModuleProgressionRules.GetTeacherLinkedModuleSlug(module.Slug);
        Module? linkedModule = linkedSlug is not null && modulesBySlug.TryGetValue(linkedSlug, out var lm)
            ? lm
            : null;

        if (!module.IsEnabledGlobally || (linkedModule is not null && !linkedModule.IsEnabledGlobally))
        {
            return new ModuleAvailabilityResult(false, "NotEnabledGlobally", []);
        }

        if (user.Role == UserRole.Admin)
        {
            return new ModuleAvailabilityResult(true, null, []);
        }

        if (user.CohortId is not null)
        {
            if (cohortOverrides.TryGetValue(module.Id, out var ownOverride) && !ownOverride)
            {
                return new ModuleAvailabilityResult(false, "NotEnabledForCohort", []);
            }

            if (linkedModule is not null
                && cohortOverrides.TryGetValue(linkedModule.Id, out var linkedOverride)
                && !linkedOverride)
            {
                return new ModuleAvailabilityResult(false, "NotEnabledForCohort", []);
            }
        }

        // Sloj 2: Vođena studentska progresija.
        if (!enforceProgression)
        {
            return new ModuleAvailabilityResult(true, null, []);
        }

        var prerequisites = ModuleProgressionRules.EvaluatePrerequisites(module.Slug, passed);
        if (prerequisites.Count == 0 || prerequisites.All(p => p.IsMet))
        {
            return new ModuleAvailabilityResult(true, null, prerequisites);
        }

        return new ModuleAvailabilityResult(false, "PrerequisitesNotMet", prerequisites);
    }
}
