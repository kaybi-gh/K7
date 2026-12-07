using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Closes the requests whose title reached the catalog. It does not matter how the title came:
/// a service that fetched it, or an administrator who added the file. A request for an artist
/// is closed by the first of its albums that arrives: the others keep their own request.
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

            arrived.AddRange(group.Where(r =>
                r.MediaType != MediaType.MusicArtist && inCatalog.Contains((r.MediaType, r.ExternalId))));
        }

        // An artist request follows its albums: the ones that just arrived, or one closed earlier.
        var artistRequests = open.Where(r => r.MediaType == MediaType.MusicArtist && r.Status == MediaRequestStatus.Approved).ToList();
        if (artistRequests.Count > 0)
        {
            var artistRequestIds = artistRequests.Select(r => r.Id).ToList();
            var withAlbum = arrived
                .Where(r => r.ParentRequestId is not null)
                .Select(r => r.ParentRequestId!.Value)
                .Concat(await context.MediaRequests
                    .AsNoTracking()
                    .Where(r => r.ParentRequestId != null
                        && artistRequestIds.Contains(r.ParentRequestId.Value)
                        && r.Status == MediaRequestStatus.Available)
                    .Select(r => r.ParentRequestId!.Value)
                    .Distinct()
                    .ToListAsync(cancellationToken))
                .ToHashSet();
            arrived.AddRange(artistRequests.Where(r => withAlbum.Contains(r.Id)));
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
    /// The titles of the catalog among the identifiers <paramref name="values"/> of one
    /// provider: movies, series and albums that can be played, and artists with an album.
    /// </summary>
    public static async Task<HashSet<(MediaType MediaType, string Value)>> FindInCatalogAsync(
        IApplicationDbContext context,
        string providerName,
        IReadOnlyCollection<string> values,
        CancellationToken cancellationToken = default)
    {
        var matches = await ExternalCatalogMatcher.FindAsync(context, providerName, values, cancellationToken);
        return matches.Select(m => (m.MediaType, m.Value)).ToHashSet();
    }
}
