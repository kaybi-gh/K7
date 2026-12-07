using K7.Server.Application.Common.Interfaces;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>Finds the persons of the catalog a provider knows under given identifiers.</summary>
public static class CatalogPersonLookup
{
    /// <summary>The catalog person of each identifier the server has. The others are left out.</summary>
    public static async Task<IReadOnlyDictionary<string, Guid>> FindCatalogPersonIdsAsync(
        this IApplicationDbContext context,
        string providerName,
        IReadOnlyCollection<string> personExternalIds,
        CancellationToken cancellationToken = default)
    {
        if (personExternalIds.Count == 0)
            return new Dictionary<string, Guid>();

        var found = await context.ExternalIds
            .AsNoTracking()
            .Where(e => e.PersonId != null && e.ProviderName == providerName && personExternalIds.Contains(e.Value))
            .Select(e => new { e.Value, PersonId = e.PersonId!.Value })
            .ToListAsync(cancellationToken);

        // Two persons of the catalog can carry one identifier after a bad match: the first is kept.
        return found
            .GroupBy(e => e.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.PersonId).First().PersonId, StringComparer.Ordinal);
    }
}
