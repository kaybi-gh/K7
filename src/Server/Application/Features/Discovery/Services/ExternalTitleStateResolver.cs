using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

public readonly record struct ExternalTitleKey(MediaType MediaType, string ExternalId);

/// <summary>What the server knows about titles of the provider, for one account.</summary>
/// <param name="CatalogMediaIds">Titles the server has with a playable file, whoever may open them.</param>
/// <param name="AccessibleMediaIds">The ones among them the account may open.</param>
/// <param name="Requests">The latest request of each title, a refused one aside.</param>
public sealed record ExternalTitleStates(
    IReadOnlyDictionary<ExternalTitleKey, Guid> CatalogMediaIds,
    IReadOnlySet<Guid> AccessibleMediaIds,
    IReadOnlySet<ExternalTitleKey> Watchlist,
    IReadOnlyDictionary<ExternalTitleKey, MediaRequest> Requests)
{
    public bool IsInCatalog(ExternalTitleKey key) => CatalogMediaIds.ContainsKey(key);

    public Guid? GetAccessibleMediaId(ExternalTitleKey key) =>
        CatalogMediaIds.TryGetValue(key, out var mediaId) && AccessibleMediaIds.Contains(mediaId) ? mediaId : null;

    /// <summary>A request whose title reached the catalog reads as available, even before the row is updated.</summary>
    public MediaRequestStatus? GetRequestStatus(ExternalTitleKey key)
    {
        if (!Requests.TryGetValue(key, out var request))
            return null;

        return request.IsOpen && IsInCatalog(key) ? MediaRequestStatus.Available : request.Status;
    }
}

/// <summary>
/// Finds, for titles of the provider, whether the server has them, whether the account kept
/// them in its watchlist and whether someone asked for them.
/// </summary>
public sealed class ExternalTitleStateResolver(IApplicationDbContext context, MediaAccessFilter mediaAccessFilter)
{
    private const int QueryChunkSize = 500;

    public async Task<ExternalTitleStates> ResolveAsync(
        string providerName,
        IReadOnlyCollection<ExternalTitleKey> keys,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default)
    {
        var catalog = new Dictionary<ExternalTitleKey, Guid>();
        var accessible = new HashSet<Guid>();
        var watchlist = new HashSet<ExternalTitleKey>();
        var requests = new Dictionary<ExternalTitleKey, MediaRequest>();
        var wanted = keys.ToHashSet();

        foreach (var chunk in wanted.Select(k => k.ExternalId).Distinct().Chunk(QueryChunkSize))
        {
            var values = chunk.ToList();

            // The same number can be a movie and a show at the provider: the kind is part of the key.
            var medias = context.Medias
                .AsNoTracking()
                .Where(m => m is Movie || m is Serie)
                .Where(m => m.ExternalIds.Any(e => e.ProviderName == providerName && values.Contains(e.Value)));
            medias = CatalogMediaAvailabilityHelper.WhereHasPlayableFiles(medias);

            var matches = await medias
                .Select(m => new
                {
                    m.Id,
                    IsShow = m is Serie,
                    Values = m.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).ToList()
                })
                .ToListAsync(cancellationToken);

            foreach (var match in matches)
            {
                foreach (var value in match.Values)
                {
                    var key = new ExternalTitleKey(match.IsShow ? MediaType.Serie : MediaType.Movie, value);
                    if (wanted.Contains(key))
                        catalog.TryAdd(key, match.Id);
                }
            }

            var watchlistRows = await context.WatchlistItems
                .AsNoTracking()
                .Where(i => i.UserId == userId && i.ProviderName == providerName && values.Contains(i.ExternalId))
                .Select(i => new { i.MediaType, i.ExternalId })
                .ToListAsync(cancellationToken);
            watchlist.UnionWith(watchlistRows.Select(i => new ExternalTitleKey(i.MediaType, i.ExternalId)));

            var requestRows = await context.MediaRequests
                .AsNoTracking()
                .Where(r => r.ProviderName == providerName && values.Contains(r.ExternalId))
                .Where(r => r.Status != MediaRequestStatus.Declined)
                .ToListAsync(cancellationToken);
            foreach (var request in requestRows.OrderByDescending(r => r.RequestedAt))
                requests.TryAdd(new ExternalTitleKey(request.MediaType, request.ExternalId), request);
        }

        if (catalog.Count > 0)
        {
            var mediaIds = catalog.Values.Distinct().ToList();
            var allowed = await mediaAccessFilter.ApplyAllAsync(
                context.Medias.AsNoTracking().Where(m => mediaIds.Contains(m.Id)),
                userId,
                sharedProfileId,
                cancellationToken);
            accessible.UnionWith(await allowed.Select(m => m.Id).ToListAsync(cancellationToken));
        }

        return new ExternalTitleStates(catalog, accessible, watchlist, requests);
    }

    public async Task<IReadOnlyList<ExternalTitleDto>> ToDtosAsync(
        string providerName,
        IReadOnlyList<ExternalTitle> titles,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default)
    {
        if (titles.Count == 0)
            return [];

        var keys = titles.Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId)).ToList();
        var states = await ResolveAsync(providerName, keys, userId, sharedProfileId, cancellationToken);
        return titles.Select(t => ToDto(t, states)).ToList();
    }

    public static ExternalTitleDto ToDto(ExternalTitle title, ExternalTitleStates states)
    {
        var key = new ExternalTitleKey(title.MediaType, title.ExternalId);
        return new ExternalTitleDto
        {
            MediaType = title.MediaType,
            ExternalId = title.ExternalId,
            Title = title.Title,
            ReleaseYear = title.ReleaseYear,
            PosterUrl = title.PosterUrl,
            BackdropUrl = title.BackdropUrl,
            Overview = title.Overview,
            Rating = title.Rating,
            CatalogMediaId = states.GetAccessibleMediaId(key),
            InWatchlist = states.Watchlist.Contains(key),
            RequestStatus = states.GetRequestStatus(key)
        };
    }
}
