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
/// is closed by the first of its albums that arrives: the others keep their own request. A
/// request for seasons of a series is closed once each of its seasons has a playable episode;
/// one made before seasons could be chosen, by the series itself.
/// </summary>
public sealed class MediaRequestAvailabilityService(
    IApplicationDbContext context,
    MediaRequestProcessor processor,
    SerieSeasonService seasons,
    TimeProvider timeProvider)
{
    /// <summary>Closes the requests whose title is in the catalog and returns them.</summary>
    public Task<IReadOnlyList<MediaRequest>> CloseArrivedAsync(CancellationToken cancellationToken = default) =>
        CloseAsync(null, cancellationToken);

    /// <summary>
    /// Closes the requests for one title whose metadata was just read. A scan reads thousands
    /// of titles: each looks at the requests that name it, not at every open request. An
    /// episode stands for its series.
    /// </summary>
    public async Task<IReadOnlyList<MediaRequest>> CloseArrivedAsync(BaseMedia media, CancellationToken cancellationToken = default)
    {
        var values = media is SerieEpisode episode
            ? await context.ExternalIds
                .AsNoTracking()
                .Where(e => e.MediaId == episode.SerieId)
                .Select(e => e.Value)
                .ToListAsync(cancellationToken)
            : media.ExternalIds.Select(e => e.Value).ToList();

        values = values.Where(v => !string.IsNullOrEmpty(v)).Distinct().ToList();
        return values.Count == 0 ? [] : await CloseAsync(values, cancellationToken);
    }

    // The requests for an artist are always read: they close with their albums, not by name.
    private async Task<IReadOnlyList<MediaRequest>> CloseAsync(List<string>? onlyValues, CancellationToken cancellationToken)
    {
        var open = await context.MediaRequests
            .Where(r => r.Status == MediaRequestStatus.Pending
                || r.Status == MediaRequestStatus.Approved
                || r.Status == MediaRequestStatus.Failed)
            .Where(r => onlyValues == null || onlyValues.Contains(r.ExternalId) || r.MediaType == MediaType.MusicArtist)
            .ToListAsync(cancellationToken);

        if (open.Count == 0)
            return [];

        var arrived = new List<MediaRequest>();
        foreach (var group in open.GroupBy(r => r.ProviderName))
        {
            var values = group.Where(r => r.MediaType != MediaType.MusicArtist).Select(r => r.ExternalId).Distinct().ToList();
            if (values.Count == 0)
                continue;

            var inCatalog = await FindInCatalogAsync(context, group.Key, values, cancellationToken);
            var candidates = group
                .Where(r => r.MediaType != MediaType.MusicArtist && inCatalog.Contains((r.MediaType, r.ExternalId)))
                .ToList();

            arrived.AddRange(candidates.Where(r => r.MediaType != MediaType.Serie || r.SeasonNumbers.Count == 0));

            // A series in the catalog may still miss the seasons a request asked for.
            var catalogSeasons = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
            foreach (var request in candidates.Where(r => r.MediaType == MediaType.Serie && r.SeasonNumbers.Count > 0))
            {
                if (!catalogSeasons.TryGetValue(request.ExternalId, out var present))
                {
                    present = await seasons.ReadCatalogSeasonsAsync(group.Key, request.ExternalId, cancellationToken);
                    catalogSeasons[request.ExternalId] = present;
                }

                if (request.SeasonNumbers.All(season => present.GetValueOrDefault(season) > 0))
                    arrived.Add(request);
            }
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
