using CriticalListeningLab.Api.Domain.Entities;

namespace CriticalListeningLab.Api.Features.Modules;

public sealed record ModulePrerequisiteStatus(string Label, bool IsMet);

public sealed record ModuleAvailabilityResult(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<ModulePrerequisiteStatus> Prerequisites);

public interface IModuleAccessService
{
    Task<bool> IsModuleAvailableAsync(Guid userId, string moduleSlug, CancellationToken ct);

    Task<ModuleAvailabilityResult> GetModuleAvailabilityAsync(Guid userId, string moduleSlug, CancellationToken ct);

    Task<IReadOnlyDictionary<string, ModuleAvailabilityResult>> GetAllModuleAvailabilitiesAsync(
        Guid userId, CancellationToken ct);

    Task<bool> IsSourceAvailableAsync(Guid userId, string moduleSlug, string sourceSlug, CancellationToken ct);

    Task<AudioSource?> FindSourceAsync(string moduleSlug, string sourceSlug, CancellationToken ct);
}
