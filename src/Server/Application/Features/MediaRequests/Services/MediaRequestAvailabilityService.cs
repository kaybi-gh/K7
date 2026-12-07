using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Closes the requests whose title reached the catalog. It does not matter how the title came:
/// a service that fetched it, or an administrator who added the file.
/// </summary>
public sealed class MediaRequestAvailabilityService(
    IApplicationDbContext context,
    MediaRequestProcessor processor,
    TimeProvider timeProvider)
{
    /// <summary>Returns the number of requests that became available.</summary>
    public async Task<int> SyncAsync(CancellationToken cancellationToken = default) =>
        (await CloseArrivedAsync(cancellationToken)).Count;

    /// <summary>Closes the requests whose title is in the catalog and returns them.</summary>
    public async Task<IReadOnlyList<MediaRequest>> CloseArrivedAsync(CancellationToken cancellationToken = default)
    {
        var open = await context.MediaRequests
            .Where(r => r.Status == MediaRequestStatus.Pending
                || r.Status == MediaRequestStatus.Approved
                || r.Status == MediaRequestStatus.Failed)
            .ToListAsync(cancellationToken);

        if (open.Count == 0)
            return [];

        var arrived = new List<MediaRequest>();
        foreach (var group in open.GroupBy(r => r.ProviderName))
        {
            var values = group.Select(r => r.ExternalId).Distinct().ToList();
            var inCatalog = await FindInCatalogAsync(context, group.Key, values, cancellationToken);

            arrived.AddRange(group.Where(r => inCatalog.Contains((r.MediaType, r.ExternalId))));
        }

        if (arrived.Count == 0)
            return [];

        var now = timeProvider.GetUtcNow();
        foreach (var request in arrived)
        {
            request.Status = MediaRequestStatus.Available;
            request.AvailableAt = now;
            request.FailureReason = null;
        }

        await context.SaveChangesAsync(cancellationToken);

        foreach (var request in arrived)
            await processor.NotifyAsync(request, cancellationToken);

        return arrived;
    }

    /// <summary>
    /// The movies and the series of the catalog that can be played, among the identifiers
    /// <paramref name="values"/> of one provider.
    /// </summary>
    public static async Task<HashSet<(MediaType MediaType, string Value)>> FindInCatalogAsync(
        IApplicationDbContext context,
        string providerName,
        IReadOnlyCollection<string> values,
        CancellationToken cancellationToken = default)
    {
        if (values.Count == 0)
            return [];

        var medias = context.Medias
            .AsNoTracking()
            .Where(m => m is Movie || m is Serie)
            .Where(m => m.ExternalIds.Any(e => e.ProviderName == providerName && values.Contains(e.Value)));
        medias = CatalogMediaAvailabilityHelper.WhereHasPlayableFiles(medias);

        var matches = await medias
            .Select(m => new
            {
                IsShow = m is Serie,
                Values = m.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).ToList()
            })
            .ToListAsync(cancellationToken);

        // The same number can be a movie and a show at the provider: the kind is part of the key.
        return matches
            .SelectMany(m => m.Values.Select(v => (MediaType: m.IsShow ? MediaType.Serie : MediaType.Movie, Value: v)))
            .ToHashSet();
    }
}
