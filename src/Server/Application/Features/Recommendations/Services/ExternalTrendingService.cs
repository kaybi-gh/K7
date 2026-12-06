using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Finds, in the catalog, the movies and series that external services list as trending this
/// week. The lists are the same for every user, so they are read once and kept half a day.
/// </summary>
public sealed class ExternalTrendingService(
    IApplicationDbContext context,
    IEnumerable<IExternalTrendingProvider> providers,
    IBoundedMemoryCache cache,
    ILogger<ExternalTrendingService> logger)
{
    private const string CacheKey = "external-trending|media-ids";

    private static readonly TimeSpan _cacheDuration = TimeSpan.FromHours(12);

    // A failed read is retried sooner than a good list is refreshed.
    private static readonly TimeSpan _failureCacheDuration = TimeSpan.FromMinutes(15);

    public async Task<IReadOnlyList<Guid>> GetTrendingMediaIdsAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out var cached) && cached is IReadOnlyList<Guid> cachedIds)
            return cachedIds;

        var mediaIds = new List<Guid>();
        var seen = new HashSet<Guid>();
        var failed = false;
        foreach (var provider in providers)
        {
            IReadOnlyList<ExternalTrendingItem> items;
            try
            {
                items = await provider.GetTrendingAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Trending list of {Provider} could not be read", provider.ProviderName);
                failed = true;
                continue;
            }

            foreach (var mediaId in await MatchCatalogAsync(provider.ProviderName, items, cancellationToken))
            {
                if (seen.Add(mediaId))
                    mediaIds.Add(mediaId);
            }
        }

        cache.SetWithSize(CacheKey, (IReadOnlyList<Guid>)mediaIds, failed ? _failureCacheDuration : _cacheDuration);
        return mediaIds;
    }

    private async Task<List<Guid>> MatchCatalogAsync(
        string providerName,
        IReadOnlyList<ExternalTrendingItem> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return [];

        var values = items.Select(i => i.ExternalId).Distinct().ToList();
        var matches = await context.ExternalIds
            .AsNoTracking()
            .Where(e => e.ProviderName == providerName && values.Contains(e.Value))
            .Where(e => e.MediaId != null && (e.Media is Movie || e.Media is Serie))
            .Select(e => new { e.Value, MediaId = e.MediaId!.Value, IsShow = e.Media is Serie })
            .ToListAsync(cancellationToken);

        // The same number can be a movie and a show at the provider: the kind is part of the key.
        var mediaIdsByKey = matches.ToLookup(m => (m.Value, m.IsShow), m => m.MediaId);
        return items.SelectMany(i => mediaIdsByKey[(i.ExternalId, i.IsShow)]).ToList();
    }
}
