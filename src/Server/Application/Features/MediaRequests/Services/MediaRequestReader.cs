using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Turns requests into what the lists show: the names of the accounts, whether the catalog has the
/// title, the albums of an artist and, for the administrators, what is wrong with the destination.
/// </summary>
public sealed class MediaRequestReader(
    IApplicationDbContext context,
    ExternalTitleStateResolver stateResolver,
    AccountNameResolver accountNames,
    MediaAccessFilter mediaAccessFilter)
{
    /// <summary>The requests with all the lists read of them. An album brought by an artist is not listed.</summary>
    public IQueryable<MediaRequest> Listed() => context.MediaRequests
        .AsNoTracking()
        .Include(r => r.User)
        .Include(r => r.DestinationLibrary)
        .Include(r => r.Participants).ThenInclude(p => p.User)
        .Include(r => r.PosterPicture)
        .AsSplitQuery()
        .Where(r => r.ParentRequestId == null);

    /// <summary>The requests as an administrator reads them, in any order.</summary>
    public async Task<List<MediaRequestDto>> ToAdminDtosAsync(
        IReadOnlyList<MediaRequest> requests, Guid userId, CancellationToken cancellationToken = default)
    {
        if (requests.Count == 0)
            return [];

        // Who asked, who waits and who decided (or whose voice accepted the request), in one batch.
        var names = await accountNames.ResolveAsync(requests.SelectMany(AccountNameResolver.AccountsOf), cancellationToken);
        var linked = (await context.LibraryRequestDestinations.AsNoTracking().Select(d => d.LibraryId).ToListAsync(cancellationToken)).ToHashSet();
        var albums = await CountAlbumsAsync(requests, cancellationToken);

        var result = new List<MediaRequestDto>(requests.Count);
        var specialAccess = new Dictionary<(Guid UserId, Guid EpisodeId), bool>();
        foreach (var group in requests.GroupBy(r => r.ProviderName))
        {
            var states = await stateResolver.ResolveAsync(group.Key, KeysOf(group), userId, sharedProfileId: null, cancellationToken);
            foreach (var mediaRequest in group)
            {
                var key = KeyOf(mediaRequest);
                // A movie the server has as a special: the administrator reads whether the author
                // may open it, to open the series to them or to bring the movie anyway.
                CatalogSpecialDto? special = null;
                if (!states.IsInCatalog(key) && states.Specials.TryGetValue(key, out var copy))
                {
                    var canOpen = await CanOpenAsync(specialAccess, mediaRequest.UserId, copy.EpisodeId, cancellationToken);
                    special = copy.ToDto(canOpen);
                }

                result.Add(mediaRequest.ToDto(
                    names,
                    states.GetAccessibleMediaId(key),
                    states.IsInCatalog(key),
                    albums: albums.GetValueOrDefault(mediaRequest.Id)) with
                {
                    DestinationMissing = mediaRequest.DestinationLibraryId is { } libraryId && !linked.Contains(libraryId),
                    CatalogSpecial = special
                });
            }
        }

        return result;
    }

    /// <summary>The requests as the account that made or joined them reads them, in any order.</summary>
    public async Task<List<MediaRequestDto>> ToOwnDtosAsync(
        IReadOnlyList<MediaRequest> requests, Guid userId, Guid? sharedProfileId, CancellationToken cancellationToken = default)
    {
        if (requests.Count == 0)
            return [];

        var names = await accountNames.ResolveAsync(requests.SelectMany(AccountNameResolver.AccountsOf), cancellationToken);
        var albums = await CountAlbumsAsync(requests, cancellationToken);

        var result = new List<MediaRequestDto>(requests.Count);
        foreach (var group in requests.GroupBy(r => r.ProviderName))
        {
            var states = await stateResolver.ResolveAsync(group.Key, KeysOf(group), userId, sharedProfileId, cancellationToken);
            foreach (var mediaRequest in group)
            {
                var key = KeyOf(mediaRequest);
                // The answer of the service is for the page of the administrators.
                result.Add(mediaRequest
                    .ToDto(
                        names,
                        states.GetAccessibleMediaId(key),
                        states.IsInCatalog(key),
                        albums: albums.GetValueOrDefault(mediaRequest.Id))
                    .WithoutFailureDetail()
                    .ForViewer(userId, isAdministrator: false));
            }
        }

        return result;
    }

    private static ExternalTitleKey KeyOf(MediaRequest request) => new(request.MediaType, request.ExternalId);

    private static List<ExternalTitleKey> KeysOf(IEnumerable<MediaRequest> requests) => requests.Select(KeyOf).Distinct().ToList();

    private Task<Dictionary<Guid, (int Total, int Available)>> CountAlbumsAsync(
        IReadOnlyList<MediaRequest> requests, CancellationToken cancellationToken) =>
        context.CountAlbumsAsync(
            requests.Where(r => r.MediaType == MediaType.MusicArtist).Select(r => r.Id).ToList(), cancellationToken);

    private async Task<bool> CanOpenAsync(
        Dictionary<(Guid UserId, Guid EpisodeId), bool> known,
        Guid userId,
        Guid episodeId,
        CancellationToken cancellationToken)
    {
        if (known.TryGetValue((userId, episodeId), out var canOpen))
            return canOpen;

        var allowed = await mediaAccessFilter.ApplyAllAsync(
            context.Medias.AsNoTracking().Where(m => m.Id == episodeId),
            userId,
            sharedProfileId: null,
            cancellationToken);
        canOpen = await allowed.AnyAsync(cancellationToken);
        known[(userId, episodeId)] = canOpen;
        return canOpen;
    }
}
