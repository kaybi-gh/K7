using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

public readonly record struct ExternalTitleKey(MediaType MediaType, string ExternalId);

/// <summary>What the server knows about titles of the provider, for one account.</summary>
/// <param name="CatalogMediaIds">Titles the server has with a playable file, whoever may open them.</param>
/// <param name="AccessibleMediaIds">The ones among them the account may open.</param>
/// <param name="Wishes">The titles in the default wish collection of the account.</param>
/// <param name="Requests">The latest request of each title, a refused one aside.</param>
/// <param name="WantedByServices">
/// The titles the catalog does not have that a media service (Radarr, Sonarr, Lidarr) watches for
/// on its own, as <see cref="MediaServiceLibraryIndex"/> last read them.
/// </param>
public sealed record ExternalTitleStates(
    IReadOnlyDictionary<ExternalTitleKey, Guid> CatalogMediaIds,
    IReadOnlySet<Guid> AccessibleMediaIds,
    IReadOnlySet<ExternalTitleKey> Wishes,
    IReadOnlyDictionary<ExternalTitleKey, MediaRequest> Requests,
    IReadOnlySet<ExternalTitleKey>? WantedByServices = null)
{
    public bool IsInCatalog(ExternalTitleKey key) => CatalogMediaIds.ContainsKey(key);

    /// <summary>
    /// A service fetches the title without a request of K7 being open for it: it reads as
    /// requested, counts against nobody's quota and is listed in nobody's requests.
    /// </summary>
    public bool IsWantedByService(ExternalTitleKey key) =>
        WantedByServices?.Contains(key) == true
        && !IsInCatalog(key)
        && !(Requests.TryGetValue(key, out var request) && request.IsOpen);

    public Guid? GetAccessibleMediaId(ExternalTitleKey key) =>
        CatalogMediaIds.TryGetValue(key, out var mediaId) && AccessibleMediaIds.Contains(mediaId) ? mediaId : null;

    /// <summary>
    /// A request whose title reached the catalog reads as available, even before the row is
    /// updated. An artist the catalog has says nothing about a request for its albums, nor a
    /// series about a request for some of its seasons.
    /// </summary>
    public MediaRequestStatus? GetRequestStatus(ExternalTitleKey key)
    {
        // Titles already monitored at a service show as accepted, the state a request has
        // while the service fetches it.
        if (IsWantedByService(key))
            return MediaRequestStatus.Approved;

        if (!Requests.TryGetValue(key, out var request))
            return null;

        return request.IsOpen && key.MediaType != MediaType.MusicArtist && request.Seasons is null && IsInCatalog(key)
            ? MediaRequestStatus.Available
            : request.Status;
    }
}

/// <summary>
/// Finds, for titles of the provider, whether the server has them, whether the account keeps
/// them in its default wish collection and whether someone asked for them.
/// </summary>
public sealed class ExternalTitleStateResolver(
    IApplicationDbContext context,
    MediaAccessFilter mediaAccessFilter,
    MediaServiceLibraryIndex libraryIndex)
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
        var wishes = new HashSet<ExternalTitleKey>();
        var requests = new Dictionary<ExternalTitleKey, MediaRequest>();
        var wanted = keys.ToHashSet();

        foreach (var chunk in wanted.Select(k => k.ExternalId).Distinct().Chunk(QueryChunkSize))
        {
            var values = chunk.ToList();

            foreach (var match in await ExternalCatalogMatcher.FindAsync(context, providerName, values, cancellationToken))
            {
                var key = new ExternalTitleKey(match.MediaType, match.Value);
                if (wanted.Contains(key))
                    catalog.TryAdd(key, match.MediaId);
            }

            // Wished before or after the title reached the catalog, the entry keeps its reference.
            var wishRows = await context.CollectionItems
                .AsNoTracking()
                .Where(i => i.Collection.UserId == userId
                    && i.Collection.IsDefault
                    && i.Collection.Kind == CollectionKind.Wishes
                    && i.ProviderName == providerName
                    && values.Contains(i.ExternalId!))
                .Select(i => new { i.ExternalMediaType, i.ExternalId })
                .ToListAsync(cancellationToken);
            wishes.UnionWith(wishRows.Select(i => new ExternalTitleKey(i.ExternalMediaType!.Value, i.ExternalId!)));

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

            // A media wished from its page in the catalog has no reference of the provider.
            var wishedMediaIds = (await context.CollectionItems
                    .AsNoTracking()
                    .Where(i => i.Collection.UserId == userId
                        && i.Collection.IsDefault
                        && i.Collection.Kind == CollectionKind.Wishes
                        && i.MediaId != null
                        && mediaIds.Contains(i.MediaId.Value))
                    .Select(i => i.MediaId!.Value)
                    .ToListAsync(cancellationToken))
                .ToHashSet();
            wishes.UnionWith(catalog.Where(c => wishedMediaIds.Contains(c.Value)).Select(c => c.Key));
            var allowed = await mediaAccessFilter.ApplyAllAsync(
                context.Medias.AsNoTracking().Where(m => mediaIds.Contains(m.Id)),
                userId,
                sharedProfileId,
                cancellationToken);
            accessible.UnionWith(await allowed.Select(m => m.Id).ToListAsync(cancellationToken));
        }

        // Read from memory: the lists of the services are kept up to date in the background.
        var wantedByServices = libraryIndex.FindWanted(wanted.Where(key => !catalog.ContainsKey(key)));

        return new ExternalTitleStates(catalog, accessible, wishes, requests, wantedByServices);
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
            Subtitle = title.Subtitle,
            ReleaseKind = title.ReleaseKind,
            ArtistExternalId = title.ParentExternalId,
            PosterUrl = title.PosterUrl,
            BackdropUrl = title.BackdropUrl,
            Overview = title.Overview,
            Rating = title.Rating,
            CatalogMediaId = states.GetAccessibleMediaId(key),
            InWishes = states.Wishes.Contains(key),
            RequestStatus = states.GetRequestStatus(key),
            InService = states.IsWantedByService(key)
        };
    }
}
