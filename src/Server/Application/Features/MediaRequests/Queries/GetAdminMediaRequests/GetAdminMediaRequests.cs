using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;

/// <summary>
/// One place for an administrator to see what users want: their requests, the titles kept
/// in wish collections that the server does not have, with how many users keep each, and the
/// problems they reported on the catalog, and the follows of series. Requests, problems and
/// follows are separate rows the page merges into one list. While requests are switched off
/// only the problems are listed: the requests, the wishes and the follows are kept, and come
/// back when requests are on again.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetAdminMediaRequestsQuery : IRequest<AdminMediaRequestsDto>;

public class GetAdminMediaRequestsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    ExternalTitleStateResolver stateResolver,
    IDiscoverySettingsService settingsService,
    MediaIssueReader issueReader,
    AccountNameResolver accountNames,
    MediaAccessFilter mediaAccessFilter)
    : IRequestHandler<GetAdminMediaRequestsQuery, AdminMediaRequestsDto>
{
    /// <summary>How many requests the list holds, latest first.</summary>
    public const int MaxRequests = 500;

    private const int MaxDemandScan = 300;
    private const int MaxDemand = 100;

    // The follows that wait first, then the latest.
    private async Task<IReadOnlyList<SerieFollowDto>> ReadFollowsAsync(CancellationToken cancellationToken)
    {
        var follows = await context.SerieFollows
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var names = await accountNames.ResolveAsync(follows.Select(f => f.UserId), cancellationToken);

        return follows
            .OrderBy(f => f.IsActive)
            .ThenByDescending(f => f.Created)
            .Select(f => f.ToDto(names.GetValueOrDefault(f.UserId), canStop: true))
            .ToList();
    }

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

    public async Task<AdminMediaRequestsDto> Handle(GetAdminMediaRequestsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new AdminMediaRequestsDto();

        var settings = await settingsService.GetAsync(cancellationToken);
        if (!settings.RequestsEnabled)
        {
            return new AdminMediaRequestsDto
            {
                IssuesEnabled = settings.IssuesEnabled,
                Issues = await issueReader.ListAsync(userId: null, cancellationToken)
            };
        }

        var requests = await context.MediaRequests
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.DestinationLibrary)
            .Include(r => r.Participants).ThenInclude(p => p.User)
            .Include(r => r.PosterPicture)
            .AsSplitQuery()
            .Where(r => r.ParentRequestId == null)
            .OrderByDescending(r => r.RequestedAt)
            .Take(MaxRequests + 1)
            .ToListAsync(cancellationToken);

        // One more than the list holds is read, to tell an administrator the list is cut.
        var truncated = requests.Count > MaxRequests;
        if (truncated)
            requests.RemoveAt(requests.Count - 1);

        // Who asked, who waits and who decided (or whose voice accepted the request), in one batch.
        var names = await accountNames.ResolveAsync(requests.SelectMany(AccountNameResolver.AccountsOf), cancellationToken);

        var linked = (await context.LibraryRequestDestinations.AsNoTracking().Select(d => d.LibraryId).ToListAsync(cancellationToken)).ToHashSet();

        var albums = await context.CountAlbumsAsync(
            requests.Where(r => r.MediaType == MediaType.MusicArtist).Select(r => r.Id).ToList(), cancellationToken);

        // Titles kept in wish collections that are still outside the catalog. An account that
        // keeps one in several collections counts once.
        var demandRows = await context.CollectionItems
            .AsNoTracking()
            .Where(i => i.Collection.Kind == CollectionKind.Wishes
                && i.MediaId == null
                && i.ExternalId != null
                && i.ProviderName != null
                && i.ExternalMediaType != null)
            .GroupBy(i => new { ProviderName = i.ProviderName!, MediaType = i.ExternalMediaType!.Value, ExternalId = i.ExternalId! })
            .Select(g => new
            {
                g.Key.ProviderName,
                g.Key.MediaType,
                g.Key.ExternalId,
                UserCount = g.Select(i => i.Collection.UserId).Distinct().Count(),
                Title = g.Min(i => i.ExternalTitle),
                ReleaseYear = g.Max(i => i.ExternalYear),
                PosterUrl = g.Max(i => i.ExternalPosterUrl),
                Subtitle = g.Max(i => i.ExternalSubtitle)
            })
            .OrderByDescending(g => g.UserCount)
            .Take(MaxDemandScan)
            .ToListAsync(cancellationToken);

        var requestDtos = new List<MediaRequestDto>(requests.Count);
        var specialAccess = new Dictionary<(Guid UserId, Guid EpisodeId), bool>();
        var demand = new List<WishDemandDto>();
        var providerNames = requests.Select(r => r.ProviderName)
            .Concat(demandRows.Select(d => d.ProviderName))
            .Distinct()
            .ToList();

        foreach (var providerName in providerNames)
        {
            var providerRequests = requests.Where(r => r.ProviderName == providerName).ToList();
            var providerDemand = demandRows.Where(d => d.ProviderName == providerName).ToList();
            var keys = providerRequests.Select(r => new ExternalTitleKey(r.MediaType, r.ExternalId))
                .Concat(providerDemand.Select(d => new ExternalTitleKey(d.MediaType, d.ExternalId)))
                .Distinct()
                .ToList();
            var states = await stateResolver.ResolveAsync(providerName, keys, userId, sharedProfileId: null, cancellationToken);

            foreach (var mediaRequest in providerRequests)
            {
                var key = new ExternalTitleKey(mediaRequest.MediaType, mediaRequest.ExternalId);
                // A movie the server has as a special: the administrator reads whether the author
                // may open it, to open the series to them or to bring the movie anyway.
                CatalogSpecialDto? special = null;
                if (!states.IsInCatalog(key) && states.Specials.TryGetValue(key, out var copy))
                {
                    var canOpen = await CanOpenAsync(specialAccess, mediaRequest.UserId, copy.EpisodeId, cancellationToken);
                    special = copy.ToDto(canOpen);
                }

                requestDtos.Add(mediaRequest.ToDto(
                    names,
                    states.GetAccessibleMediaId(key),
                    states.IsInCatalog(key),
                    albums: albums.GetValueOrDefault(mediaRequest.Id)) with
                {
                    DestinationMissing = mediaRequest.DestinationLibraryId is { } libraryId && !linked.Contains(libraryId),
                    CatalogSpecial = special
                });
            }

            foreach (var row in providerDemand)
            {
                var key = new ExternalTitleKey(row.MediaType, row.ExternalId);
                if (states.IsInCatalog(key))
                    continue;

                demand.Add(new WishDemandDto
                {
                    MediaType = row.MediaType,
                    ExternalId = row.ExternalId,
                    Title = row.Title ?? string.Empty,
                    ReleaseYear = row.ReleaseYear,
                    PosterUrl = row.PosterUrl,
                    Subtitle = row.Subtitle,
                    UserCount = row.UserCount,
                    RequestStatus = states.GetRequestStatus(key)
                });
            }
        }

        return new AdminMediaRequestsDto
        {
            RequestsEnabled = settings.RequestsEnabled,
            Requests = requestDtos.OrderByDescending(r => r.Created).ToList(),
            RequestsTruncated = truncated,
            Demand = demand
                .OrderByDescending(d => d.UserCount)
                .ThenBy(d => d.Title, StringComparer.OrdinalIgnoreCase)
                .Take(MaxDemand)
                .ToList(),
            IssuesEnabled = settings.IssuesEnabled,
            Issues = await issueReader.ListAsync(userId: null, cancellationToken),
            SerieFollows = await ReadFollowsAsync(cancellationToken)
        };
    }
}
