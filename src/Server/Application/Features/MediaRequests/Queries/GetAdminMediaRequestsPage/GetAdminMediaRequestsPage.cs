using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequestsPage;

/// <summary>
/// One page of what users want: their requests, the follows of series, the titles only kept in wish
/// collections and the problems they reported, in one list without a limit. While requests are
/// switched off only the problems are listed, as in <c>GetAdminMediaRequests</c>.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetAdminMediaRequestsPageQuery : IRequest<MediaRequestsPageDto>
{
    public MediaRequestsPageRequest Filter { get; init; } = new();
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetAdminMediaRequestsPageQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoverySettingsService settingsService,
    MediaRequestReader requestReader,
    MediaIssueReader issueReader,
    AccountNameResolver accountNames,
    MediaServiceLibraryIndex libraryIndex,
    TimeProvider timeProvider)
    : IRequestHandler<GetAdminMediaRequestsPageQuery, MediaRequestsPageDto>
{
    private const int LookupChunkSize = 500;

    public async Task<MediaRequestsPageDto> Handle(GetAdminMediaRequestsPageQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new MediaRequestsPageDto();

        var settings = await settingsService.GetAsync(cancellationToken);
        var wishes = new Dictionary<(MediaType, string), WishDemandDto>();
        var rows = new List<MediaRequestListRow>();
        if (settings.RequestsEnabled)
        {
            wishes = await ReadWishesAsync(cancellationToken);
            await AddTitlesAsync(rows, wishes, cancellationToken);
            await AddFollowsAsync(rows, cancellationToken);
        }

        await AddIssuesAsync(rows, cancellationToken);

        if (request.Filter is { Key: null, Search.Length: > 0 })
        {
            var names = await accountNames.ResolveAsync(rows.SelectMany(r => r.UserIds.Take(1)), cancellationToken);
            rows = rows.ConvertAll(r => r with { UserName = r.UserIds.Select(id => names.GetValueOrDefault(id)).FirstOrDefault() });
        }

        var listed = MediaRequestList.Apply(rows, request.Filter, timeProvider.GetUtcNow(), searchRequesters: true);
        var pageSize = PagingDefaults.ClampPageSize(request.PageSize);
        var page = listed
            .Skip((PagingDefaults.ClampPageNumber(request.PageNumber) - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new MediaRequestsPageDto
        {
            Items = await ToEntriesAsync(page, wishes, userId, cancellationToken),
            TotalCount = listed.Count,
            RequestsEnabled = settings.RequestsEnabled,
            IssuesEnabled = settings.IssuesEnabled
        };
    }

    /// <summary>
    /// The titles of the wish collections the catalog does not have, with how many accounts keep each: an
    /// account that keeps one in several collections counts once.
    /// </summary>
    private async Task<Dictionary<(MediaType, string), WishDemandDto>> ReadWishesAsync(CancellationToken cancellationToken)
    {
        var wished = await context.CollectionItems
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
            .ToListAsync(cancellationToken);

        var result = new Dictionary<(MediaType, string), WishDemandDto>();
        foreach (var provider in wished.GroupBy(w => w.ProviderName))
        {
            var catalog = await FindInCatalogAsync(provider.Key, provider.Select(w => w.ExternalId), cancellationToken);
            foreach (var wish in provider.Where(w => !catalog.Contains(new ExternalTitleKey(w.MediaType, w.ExternalId))))
            {
                result[(wish.MediaType, wish.ExternalId)] = new WishDemandDto
                {
                    MediaType = wish.MediaType,
                    ExternalId = wish.ExternalId,
                    Title = wish.Title ?? string.Empty,
                    ReleaseYear = wish.ReleaseYear,
                    PosterUrl = wish.PosterUrl,
                    Subtitle = wish.Subtitle,
                    UserCount = wish.UserCount
                };
            }
        }

        return result;
    }

    /// <summary>One line per request, then one per wished title nobody asked for.</summary>
    private async Task AddTitlesAsync(
        List<MediaRequestListRow> rows, Dictionary<(MediaType, string), WishDemandDto> wishes, CancellationToken cancellationToken)
    {
        var requests = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.ParentRequestId == null)
            .Select(r => new
            {
                r.Id,
                r.ProviderName,
                r.MediaType,
                r.ExternalId,
                r.Title,
                r.ReleaseYear,
                r.Subtitle,
                r.Status,
                r.RequestedAt,
                r.UserId,
                AsksSeasons = r.Seasons != null,
                Participants = r.Participants.Select(p => p.UserId).ToList()
            })
            .ToListAsync(cancellationToken);

        // An open request whose title reached the catalog reads as available before its row is updated:
        // the rule of DiscoveryMappings.ToDto, which the state filter has to follow.
        var arrived = new HashSet<Guid>();
        var open = requests.Where(r => !r.AsksSeasons
            && r.MediaType != MediaType.MusicArtist
            && r.Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed);
        foreach (var provider in open.GroupBy(r => r.ProviderName))
        {
            var catalog = await FindInCatalogAsync(provider.Key, provider.Select(r => r.ExternalId), cancellationToken);
            arrived.UnionWith(provider
                .Where(r => catalog.Contains(new ExternalTitleKey(r.MediaType, r.ExternalId)))
                .Select(r => r.Id));
        }

        rows.AddRange(requests.Select(r =>
        {
            Guid[] userIds = [r.UserId, .. r.Participants.Where(id => id != r.UserId)];
            return new MediaRequestListRow
            {
                Id = r.Id,
                Key = MediaRequestList.RequestKey(r.Id),
                Kind = RequestEntryKind.Request,
                MediaType = r.MediaType,
                ExternalId = r.ExternalId,
                Title = r.Title,
                ReleaseYear = r.ReleaseYear,
                Subtitle = r.Subtitle,
                Status = arrived.Contains(r.Id) ? MediaRequestStatus.Available : r.Status,
                Created = r.RequestedAt,
                WishCount = wishes.GetValueOrDefault((r.MediaType, r.ExternalId))?.UserCount ?? 0,
                RequesterCount = userIds.Length,
                UserIds = userIds
            };
        }));

        var requested = requests.Select(r => (r.MediaType, r.ExternalId)).ToHashSet();
        var onlyWished = wishes.Keys.Where(title => !requested.Contains(title)).ToList();
        if (onlyWished.Count == 0)
            return;

        // An album an artist request brought is not a line of its own, but its state shows on the wish.
        var brought = (await context.MediaRequests
                .AsNoTracking()
                .Where(r => r.ParentRequestId != null && r.Status != MediaRequestStatus.Declined)
                .Select(r => new { r.MediaType, r.ExternalId, r.Status, r.RequestedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(r => (r.MediaType, r.ExternalId))
            .ToDictionary(g => g.Key, g => g.MaxBy(r => r.RequestedAt)!.Status);

        // Titles already monitored at a service show as accepted, the state a request has meanwhile.
        var monitored = libraryIndex.FindWanted(onlyWished.Select(t => new ExternalTitleKey(t.Item1, t.Item2))).ToHashSet();
        foreach (var title in onlyWished)
        {
            MediaRequestStatus? status = monitored.Contains(new ExternalTitleKey(title.Item1, title.Item2))
                ? MediaRequestStatus.Approved
                : brought.TryGetValue(title, out var albumStatus) ? albumStatus : null;
            var wish = wishes[title] = wishes[title] with { RequestStatus = status };
            rows.Add(new MediaRequestListRow
            {
                Key = MediaRequestList.WishKey(wish.MediaType, wish.ExternalId),
                Kind = RequestEntryKind.Wish,
                MediaType = wish.MediaType,
                ExternalId = wish.ExternalId,
                Title = wish.Title,
                ReleaseYear = wish.ReleaseYear,
                Subtitle = wish.Subtitle,
                Status = status,
                WishCount = wish.UserCount
            });
        }
    }

    private async Task AddFollowsAsync(List<MediaRequestListRow> rows, CancellationToken cancellationToken)
    {
        var follows = await context.SerieFollows
            .AsNoTracking()
            .Select(f => new { f.Id, f.ExternalId, f.Title, f.IsActive, f.Created, f.UserId })
            .ToListAsync(cancellationToken);
        rows.AddRange(follows.Select(f => new MediaRequestListRow
        {
            Id = f.Id,
            Key = MediaRequestList.FollowKey(f.Id),
            Kind = RequestEntryKind.Request,
            IsFollow = true,
            MediaType = MediaType.Serie,
            ExternalId = f.ExternalId,
            Title = f.Title,
            Status = MediaRequestList.StatusOfFollow(f.IsActive),
            Created = f.Created,
            UserIds = [f.UserId]
        }));
    }

    private async Task AddIssuesAsync(List<MediaRequestListRow> rows, CancellationToken cancellationToken)
    {
        var issues = await context.MediaIssues
            .AsNoTracking()
            .Select(i => new { i.Id, i.MediaType, i.Title, i.Subtitle, i.Status, i.ReportedAt, i.UserId })
            .ToListAsync(cancellationToken);
        rows.AddRange(issues.Select(i => new MediaRequestListRow
        {
            Id = i.Id,
            Key = MediaRequestList.IssueKey(i.Id),
            Kind = RequestEntryKind.Problem,
            MediaType = i.MediaType,
            Title = i.Title,
            Subtitle = i.Subtitle,
            IssueStatus = i.Status,
            Created = i.ReportedAt,
            UserIds = [i.UserId]
        }));
    }

    private async Task<HashSet<ExternalTitleKey>> FindInCatalogAsync(
        string providerName, IEnumerable<string> externalIds, CancellationToken cancellationToken)
    {
        var found = new HashSet<ExternalTitleKey>();
        foreach (var chunk in externalIds.Distinct().Chunk(LookupChunkSize))
        {
            var matches = await ExternalCatalogMatcher.FindAsync(context, providerName, chunk.ToList(), cancellationToken);
            found.UnionWith(matches.Select(m => new ExternalTitleKey(m.MediaType, m.Value)));
        }

        return found;
    }

    private async Task<List<MediaRequestListEntryDto>> ToEntriesAsync(
        List<MediaRequestListRow> page,
        Dictionary<(MediaType, string), WishDemandDto> wishes,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var entries = new Dictionary<string, MediaRequestListEntryDto>();
        var requestIds = page.Where(r => r is { Kind: RequestEntryKind.Request, IsFollow: false }).Select(r => r.Id).ToList();
        if (requestIds.Count > 0)
        {
            var requests = await requestReader.Listed().Where(r => requestIds.Contains(r.Id)).ToListAsync(cancellationToken);
            foreach (var dto in await requestReader.ToAdminDtosAsync(requests, userId, cancellationToken))
                Add(MediaRequestList.ToEntry(dto, wishes.GetValueOrDefault((dto.MediaType, dto.ExternalId))));
        }

        var followIds = page.Where(r => r.IsFollow).Select(r => r.Id).ToList();
        if (followIds.Count > 0)
        {
            var follows = await context.SerieFollows.AsNoTracking().Where(f => followIds.Contains(f.Id)).ToListAsync(cancellationToken);
            var names = await accountNames.ResolveAsync(follows.Select(f => f.UserId), cancellationToken);
            foreach (var follow in follows)
                Add(MediaRequestList.ToEntry(follow.ToDto(names.GetValueOrDefault(follow.UserId), canStop: true)));
        }

        var issueIds = page.Where(r => r.Kind == RequestEntryKind.Problem).Select(r => r.Id).ToList();
        if (issueIds.Count > 0)
        {
            var issues = await context.MediaIssues.AsNoTracking().Where(i => issueIds.Contains(i.Id)).ToListAsync(cancellationToken);
            foreach (var dto in await issueReader.ToDtosAsync(issues, cancellationToken))
                Add(MediaRequestList.ToEntry(dto));
        }

        foreach (var row in page.Where(r => r.Kind == RequestEntryKind.Wish))
            Add(MediaRequestList.ToEntry(wishes[(row.MediaType, row.ExternalId)]));

        // A line deleted since the rows were read is gone from the page.
        return page.Where(r => entries.ContainsKey(r.Key)).Select(r => entries[r.Key]).ToList();

        void Add(MediaRequestListEntryDto entry) => entries[entry.Key] = entry;
    }
}
