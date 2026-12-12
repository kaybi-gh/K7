using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Helpers;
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
    /// <summary>The account the states are read for.</summary>
    public Guid ViewerId { get; init; }

    /// <summary>
    /// Every open request of each title, with the accounts waiting for it: one for a title, one
    /// per set of seasons for a series.
    /// </summary>
    public IReadOnlyDictionary<ExternalTitleKey, IReadOnlyList<MediaRequest>> OpenRequests { get; init; } =
        new Dictionary<ExternalTitleKey, IReadOnlyList<MediaRequest>>();

    /// <summary>What the account may ask for, by kind. Null when the list offers no request in the menus of its cards.</summary>
    public IReadOnlyDictionary<MediaType, MediaRequestOffer>? Offers { get; init; }

    /// <summary>
    /// The movies the catalog does not have as movies but as specials of a series, a copy the
    /// account may open first (<see cref="SpecialMovieMatcher"/>).
    /// </summary>
    public IReadOnlyDictionary<ExternalTitleKey, SpecialMovieCopy> Specials { get; init; } =
        new Dictionary<ExternalTitleKey, SpecialMovieCopy>();

    /// <summary>The episodes among <see cref="Specials"/> the account may open.</summary>
    public IReadOnlySet<Guid> AccessibleSpecialIds { get; init; } = new HashSet<Guid>();

    public bool IsInCatalog(ExternalTitleKey key) => CatalogMediaIds.ContainsKey(key);

    /// <summary>
    /// The special the account may open for a movie the catalog has no copy of. Such a movie is
    /// on the server for the account: nothing more to ask. A special it may not open is not: it
    /// may ask, and the request waits for an administrator (<see cref="GetHiddenSpecial"/>).
    /// </summary>
    public SpecialMovieCopy? GetOpenSpecial(ExternalTitleKey key) =>
        !IsInCatalog(key) && Specials.TryGetValue(key, out var copy) && AccessibleSpecialIds.Contains(copy.EpisodeId)
            ? copy
            : null;

    /// <summary>The special of a movie the catalog has no copy of, that the account may not open.</summary>
    public SpecialMovieCopy? GetHiddenSpecial(ExternalTitleKey key) =>
        !IsInCatalog(key) && Specials.TryGetValue(key, out var copy) && !AccessibleSpecialIds.Contains(copy.EpisodeId)
            ? copy
            : null;

    /// <summary>The account waits for an open request of the title: its own, or one it added its voice to.</summary>
    public bool IsRequestedBy(ExternalTitleKey key, Guid userId) =>
        OpenRequests.TryGetValue(key, out var open) && open.Any(r => r.HasRequester(userId));

    /// <summary>The pending requests of the title the account may add its voice to: not its own, not an album an artist brought.</summary>
    public IReadOnlyList<MediaRequest> JoinableBy(ExternalTitleKey key, Guid userId) =>
        OpenRequests.TryGetValue(key, out var open)
            ? open.Where(r => r is { Status: MediaRequestStatus.Pending, ParentRequestId: null } && !r.HasRequester(userId))
                .OrderBy(r => r.RequestedAt)
                .ToList()
            : [];

    /// <summary>
    /// What the menu of the card of a title offers the account (see <see cref="ExternalTitleDto.RequestAction"/>):
    /// nothing without <see cref="Offers"/>, without the right, or when the title is on the server,
    /// fetched by a service or already asked; adding a voice to a pending request of someone
    /// else; asking for it. Either is <see cref="ExternalTitleRequestAction.QuotaReached"/> when
    /// what is left of the quota is less than it costs. An album of a kind of release the account
    /// may not ask for (<paramref name="releaseKind"/>) offers nothing, nor does a pending artist
    /// asked with such a kind.
    /// </summary>
    public (ExternalTitleRequestAction Action, Guid? JoinableRequestId) GetRequestAction(ExternalTitleKey key, string? releaseKind = null)
    {
        if (Offers is null || !Offers.TryGetValue(key.MediaType, out var offer) || !offer.MayRequest)
            return (ExternalTitleRequestAction.None, null);

        if (key.MediaType == MediaType.MusicAlbum && offer.ReleaseKinds is { } allowed
            && !allowed.Contains(MediaRequestRights.RequestableKindOf(releaseKind)))
            return (ExternalTitleRequestAction.None, null);

        // An artist the server has may still be asked for: its albums come with it.
        if ((key.MediaType != MediaType.MusicArtist && IsInCatalog(key)) || GetOpenSpecial(key) is not null || IsWantedByService(key))
            return (ExternalTitleRequestAction.State, null);

        var joinable = JoinableBy(key, ViewerId)
            .Where(r => r.MediaType != MediaType.MusicArtist || offer.ReleaseKinds is not { } kinds
                || MusicReleaseKinds.Split(r.ReleaseKinds).All(kinds.Contains))
            .ToList();
        if (joinable.Count > 0)
        {
            var cost = joinable.Min(r => r.QuotaCost);
            return offer.QuotaRemaining is { } left && left < cost
                ? (ExternalTitleRequestAction.QuotaReached, null)
                : (ExternalTitleRequestAction.Join, joinable.Count == 1 ? joinable[0].Id : null);
        }

        // Asked already, or followed: the card shows where it stands. A series asked for some
        // seasons is asked for the others on its page.
        if (OpenRequests.ContainsKey(key) || (Requests.TryGetValue(key, out var latest) && latest.IsFollowing))
            return (ExternalTitleRequestAction.State, null);

        return offer.QuotaRemaining is 0
            ? (ExternalTitleRequestAction.QuotaReached, null)
            : (ExternalTitleRequestAction.Request, null);
    }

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
/// <remarks>
/// <paramref name="offerReader"/> reads what the account may ask for, for the lists that offer a
/// request in the menus of their cards (<c>requestOffers</c>). Without it, they offer none.
/// </remarks>
public sealed class ExternalTitleStateResolver(
    IApplicationDbContext context,
    MediaAccessFilter mediaAccessFilter,
    MediaServiceLibraryIndex libraryIndex,
    MediaRequestOfferReader? offerReader = null)
{
    private const int QueryChunkSize = 500;

    public async Task<ExternalTitleStates> ResolveAsync(
        string providerName,
        IReadOnlyCollection<ExternalTitleKey> keys,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default,
        bool requestOffers = false)
    {
        var catalog = new Dictionary<ExternalTitleKey, Guid>();
        var copies = new Dictionary<ExternalTitleKey, List<Guid>>();
        var open = new Dictionary<ExternalTitleKey, List<MediaRequest>>();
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
                if (!wanted.Contains(key))
                    continue;

                if (!copies.TryGetValue(key, out var ids))
                    copies[key] = ids = [];
                ids.Add(match.MediaId);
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
                .Include(r => r.Participants)
                .Where(r => r.ProviderName == providerName && values.Contains(r.ExternalId))
                .Where(r => r.Status != MediaRequestStatus.Declined)
                .ToListAsync(cancellationToken);
            foreach (var request in requestRows.OrderByDescending(r => r.RequestedAt))
            {
                var key = new ExternalTitleKey(request.MediaType, request.ExternalId);
                requests.TryAdd(key, request);
                if (request.IsOpen)
                {
                    if (!open.TryGetValue(key, out var list))
                        open[key] = list = [];
                    list.Add(request);
                }
            }
        }

        if (copies.Count > 0)
        {
            var mediaIds = copies.Values.SelectMany(ids => ids).Distinct().ToList();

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
            wishes.UnionWith(copies.Where(c => c.Value.Any(wishedMediaIds.Contains)).Select(c => c.Key));
            var allowed = await mediaAccessFilter.ApplyAllAsync(
                context.Medias.AsNoTracking().Where(m => mediaIds.Contains(m.Id)),
                userId,
                sharedProfileId,
                cancellationToken);
            accessible.UnionWith(await allowed.Select(m => m.Id).ToListAsync(cancellationToken));

            // The server can hold a title twice under the same number: two libraries, a copy
            // shared by another server. The card leads to one the account may open when there is
            // one, whatever order the database returns the copies in.
            foreach (var (key, ids) in copies)
            {
                var ordered = ids.Distinct().Order().ToList();
                catalog[key] = ordered.FirstOrDefault(accessible.Contains, ordered[0]);
            }
        }

        var (specials, accessibleSpecials) = await ResolveSpecialsAsync(
            providerName, wanted, catalog, userId, sharedProfileId, cancellationToken);

        // Read from memory: the lists of the services are kept up to date in the background.
        var wantedByServices = libraryIndex.FindWanted(wanted.Where(key => !catalog.ContainsKey(key)));

        var offers = requestOffers && offerReader is not null
            ? await offerReader.ReadAsync(userId, wanted.Select(k => k.MediaType), cancellationToken)
            : null;

        return new ExternalTitleStates(catalog, accessible, wishes, requests, wantedByServices)
        {
            ViewerId = userId,
            OpenRequests = open.ToDictionary(o => o.Key, o => (IReadOnlyList<MediaRequest>)o.Value),
            Offers = offers,
            Specials = specials,
            AccessibleSpecialIds = accessibleSpecials
        };
    }

    // The TMDb movies asked about that the catalog has only as specials of a series. For each,
    // a copy the account may open comes first.
    private async Task<(Dictionary<ExternalTitleKey, SpecialMovieCopy> Specials, HashSet<Guid> Accessible)> ResolveSpecialsAsync(
        string providerName,
        IEnumerable<ExternalTitleKey> wanted,
        IReadOnlyDictionary<ExternalTitleKey, Guid> catalog,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken)
    {
        var specials = new Dictionary<ExternalTitleKey, SpecialMovieCopy>();
        var accessible = new HashSet<Guid>();
        if (!MediaExternalIdRules.IsTmdbProvider(providerName))
            return (specials, accessible);

        var movieIds = wanted
            .Where(k => k.MediaType == MediaType.Movie && !catalog.ContainsKey(k))
            .Select(k => k.ExternalId)
            .Distinct()
            .ToList();
        var copies = new List<SpecialMovieCopy>();
        foreach (var chunk in movieIds.Chunk(QueryChunkSize))
            copies.AddRange(await SpecialMovieMatcher.FindAsync(context, chunk, cancellationToken));
        if (copies.Count == 0)
            return (specials, accessible);

        var episodeIds = copies.Select(c => c.EpisodeId).Distinct().ToList();
        var allowed = await mediaAccessFilter.ApplyAllAsync(
            context.Medias.AsNoTracking().Where(m => episodeIds.Contains(m.Id)),
            userId,
            sharedProfileId,
            cancellationToken);
        accessible.UnionWith(await allowed.Select(m => m.Id).ToListAsync(cancellationToken));

        foreach (var group in copies.GroupBy(c => c.TmdbMovieId))
        {
            var key = new ExternalTitleKey(MediaType.Movie, group.Key);
            specials[key] = group.FirstOrDefault(c => accessible.Contains(c.EpisodeId)) ?? group.First();
        }

        return (specials, accessible);
    }

    /// <summary>The catalog has the title with a playable file in a copy the account may open.</summary>
    public async Task<bool> IsOpenInCatalogAsync(
        string providerName,
        ExternalTitleKey key,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default)
    {
        var states = await ResolveAsync(providerName, [key], userId, sharedProfileId, cancellationToken);
        return states.GetAccessibleMediaId(key) is not null;
    }

    public async Task<IReadOnlyList<ExternalTitleDto>> ToDtosAsync(
        string providerName,
        IReadOnlyList<ExternalTitle> titles,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default,
        bool requestOffers = false)
    {
        if (titles.Count == 0)
            return [];

        var keys = titles.Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId)).ToList();
        var states = await ResolveAsync(providerName, keys, userId, sharedProfileId, cancellationToken, requestOffers);
        return titles.Select(t => ToDto(t, states)).ToList();
    }

    public static ExternalTitleDto ToDto(ExternalTitle title, ExternalTitleStates states)
    {
        var key = new ExternalTitleKey(title.MediaType, title.ExternalId);
        var (action, joinableRequestId) = states.GetRequestAction(key, title.ReleaseKind);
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
            CatalogMediaId = states.GetAccessibleMediaId(key) ?? states.GetOpenSpecial(key)?.EpisodeId,
            CatalogSpecial = states.GetOpenSpecial(key)?.ToDto(),
            InWishes = states.Wishes.Contains(key),
            RequestStatus = states.GetRequestStatus(key),
            InService = states.IsWantedByService(key),
            RequestedByYou = states.ViewerId != Guid.Empty && states.IsRequestedBy(key, states.ViewerId),
            RequestAction = action,
            JoinableRequestId = joinableRequestId
        };
    }
}
