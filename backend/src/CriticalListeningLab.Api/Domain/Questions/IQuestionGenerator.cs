using CriticalListeningLab.Api.Domain.Entities;

namespace CriticalListeningLab.Api.Domain.Questions;

public sealed record QuestionGenerationContext(
    ExerciseLevel Level,
    int QuestionCount,
    Random Random,
    IReadOnlyList<AudioAsset>? AssetPool = null);

public interface IQuestionGenerator
{
    ExerciseType ExerciseType { get; }

    IReadOnlyList<GeneratedQuestion> Generate(QuestionGenerationContext context);
}

public static class AssetPoolSelector
{
    public static IReadOnlyList<AudioAsset> FilterByCategories(
        IReadOnlyList<AudioAsset>? pool,
        IReadOnlyList<AudioCategory> allowedCategories,
        bool requireMono = false)
    {
        if (pool is null || pool.Count == 0)
        {
            throw new InvalidOperationException("Nema dostupnih audio asseta u bazenu za generiranje pitanja.");
        }

        var categorySet = allowedCategories.ToHashSet();
        var matches = pool
            .Where(a => a.IsEnabled
                        && a.Category.HasValue
                        && categorySet.Contains(a.Category.Value)
                        && (!requireMono || a.ChannelCount == 1))
            .OrderBy(a => a.Id)
            .ToList();

        if (matches.Count == 0 && requireMono)
        {
            // Fallback na stereo assete koji se u DSP lancu konvertiraju u mono (L+R)/2.
            matches = pool
                .Where(a => a.IsEnabled && a.Category.HasValue && categorySet.Contains(a.Category.Value))
                .OrderBy(a => a.Id)
                .ToList();
        }

        if (matches.Count == 0)
        {
            throw new InvalidOperationException(
                $"Nema dostupnih audio asseta za kategorije: {string.Join(", ", allowedCategories)}.");
        }

        return matches;
    }

    public static AudioAsset PickRandom(IReadOnlyList<AudioAsset> candidates, Random random) =>
        candidates[random.Next(candidates.Count)];

    public static IReadOnlyDictionary<string, IReadOnlyList<AudioAsset>> GroupStems(
        IReadOnlyList<AudioAsset>? pool,
        IReadOnlyList<string> allowedStemGroups)
    {
        if (pool is null || pool.Count == 0)
        {
            throw new InvalidOperationException("Nema dostupnih stemova za Rough Mix vjezbu.");
        }

        var allowed = allowedStemGroups.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = pool
            .Where(a => a.IsEnabled
                        && !string.IsNullOrWhiteSpace(a.StemGroupKey)
                        && !string.IsNullOrWhiteSpace(a.StemRole)
                        && allowed.Contains(a.StemGroupKey))
            .GroupBy(a => a.StemGroupKey!, StringComparer.OrdinalIgnoreCase)
            .Where(g => RoughMixStemRoles.Ordered.All(role =>
                g.Any(a => string.Equals(a.StemRole, role, StringComparison.OrdinalIgnoreCase))))
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<AudioAsset>)RoughMixStemRoles.Ordered
                    .Select(role => g.First(a => string.Equals(a.StemRole, role, StringComparison.OrdinalIgnoreCase)))
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        if (groups.Count == 0)
        {
            throw new InvalidOperationException(
                $"Nema kompletnih 4-stem grupa za: {string.Join(", ", allowedStemGroups)}.");
        }

        return groups;
    }
}
