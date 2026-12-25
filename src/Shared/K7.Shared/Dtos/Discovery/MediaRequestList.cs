using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// The rules of the request lists. The server applies them to its light rows, and the client to the
/// whole list of a server that has no page of it.
/// </summary>
public static class MediaRequestList
{
    /// <param name="searchRequesters">The search also reads who asked: for the administrators.</param>
    public static IReadOnlyList<T> Apply<T>(
        IEnumerable<T> rows, MediaRequestsPageRequest request, DateTimeOffset now, bool searchRequesters)
        where T : IMediaRequestListRow
    {
        if (request.Key is { } key)
            return [.. rows.Where(r => r.Key == key)];

        if (request.Search?.Trim() is { Length: > 0 } search)
        {
            rows = rows.Where(r => Contains(r.Title, search)
                || Contains(r.Subtitle, search)
                || (searchRequesters && Contains(r.UserName, search)));
        }

        if (request.Kind is { } kind)
            rows = rows.Where(r => r.Kind == kind);

        if (request.Status is { } status)
            rows = rows.Where(r => r.IssueStatus is null && r.Status == status);

        if (request.IssueStatus is { } issueStatus)
            rows = rows.Where(r => r.IssueStatus == issueStatus);

        if (request.MediaType is { } mediaType)
            rows = rows.Where(r => FamilyOf(r.MediaType) == mediaType);

        // A title nobody asked for has no requester and no date: these two filters leave it out.
        if (request.RequesterId is { } requesterId)
            rows = rows.Where(r => r.UserIds.Contains(requesterId));

        if (request.PeriodDays is > 0 and var days)
        {
            var since = now.AddDays(-days);
            rows = rows.Where(r => r.Created >= since);
        }

        // The key settles ties: without it a line could show on two pages, or on none.
        return [.. Order(rows, request.Sort).ThenBy(r => r.Key, StringComparer.Ordinal)];
    }

    /// <summary>The list a server without paging sends to the administrators.</summary>
    public static MediaRequestsPageDto FromWhole(AdminMediaRequestsDto data)
    {
        var demand = new Dictionary<(MediaType, string), WishDemandDto>();
        foreach (var item in data.Demand)
            demand[(item.MediaType, item.ExternalId)] = item;

        var requested = data.Requests.Select(r => (r.MediaType, r.ExternalId)).ToHashSet();
        List<MediaRequestListEntryDto> items =
        [
            .. data.Requests.Select(r => ToEntry(r, demand.GetValueOrDefault((r.MediaType, r.ExternalId)))),
            .. data.Demand.Where(d => !requested.Contains((d.MediaType, d.ExternalId))).Select(ToEntry),
            .. data.SerieFollows.Select(ToEntry),
            .. data.Issues.Select(ToEntry)
        ];
        return new MediaRequestsPageDto
        {
            Items = items,
            TotalCount = items.Count,
            RequestsEnabled = data.RequestsEnabled,
            IssuesEnabled = data.IssuesEnabled,
            Truncated = data.RequestsTruncated
        };
    }

    /// <summary>The two lists a server without paging sends to an account.</summary>
    public static MediaRequestsPageDto FromWhole(IReadOnlyList<MediaRequestDto> requests, IReadOnlyList<MediaIssueDto> issues)
    {
        List<MediaRequestListEntryDto> items = [.. requests.Select(ToOwnEntry), .. issues.Select(ToEntry)];
        return new MediaRequestsPageDto { Items = items, TotalCount = items.Count };
    }

    /// <summary>A request in the list of the administrators.</summary>
    public static MediaRequestListEntryDto ToEntry(MediaRequestDto request, WishDemandDto? demand) => new()
    {
        Key = RequestKey(request.Id),
        MediaType = request.MediaType,
        ExternalId = request.ExternalId,
        Title = request.Title,
        ReleaseYear = request.ReleaseYear,
        Subtitle = request.Subtitle,
        PosterUrl = request.PosterUrl ?? demand?.PosterUrl,
        Status = request.Status,
        WishCount = demand?.UserCount ?? 0,
        Request = request
    };

    /// <summary>A request in the list of the account that made or joined it.</summary>
    public static MediaRequestListEntryDto ToOwnEntry(MediaRequestDto request) =>
        ToEntry(request, demand: null) with
        {
            Key = OwnRequestKey(request.Id),
            Status = ShownStatus(request.MediaType, request.CatalogMediaId, request.Status)
        };

    /// <summary>A title that is only wished.</summary>
    public static MediaRequestListEntryDto ToEntry(WishDemandDto wish) => new()
    {
        Key = WishKey(wish.MediaType, wish.ExternalId),
        MediaType = wish.MediaType,
        ExternalId = wish.ExternalId,
        Title = wish.Title,
        ReleaseYear = wish.ReleaseYear,
        Subtitle = wish.Subtitle,
        PosterUrl = wish.PosterUrl,
        Status = wish.RequestStatus,
        WishCount = wish.UserCount
    };

    public static MediaRequestListEntryDto ToEntry(SerieFollowDto follow) => new()
    {
        Key = FollowKey(follow.Id),
        MediaType = MediaType.Serie,
        ExternalId = follow.ExternalId,
        Title = follow.Title,
        PosterUrl = follow.PosterUrl,
        Status = StatusOfFollow(follow.IsActive),
        SerieFollow = follow
    };

    public static MediaRequestListEntryDto ToEntry(MediaIssueDto issue) => new()
    {
        Key = IssueKey(issue.Id),
        MediaType = issue.MediaType,
        Title = issue.Title,
        Subtitle = issue.Subtitle,
        Issue = issue
    };

    public static string RequestKey(Guid requestId) => requestId.ToString("N");

    public static string OwnRequestKey(Guid requestId) => $"request-{requestId:N}";

    public static string IssueKey(Guid issueId) => $"issue-{issueId:N}";

    public static string FollowKey(Guid followId) => $"follow-{followId:N}";

    /// <summary>The kind of the title as in the address of its page, then its number.</summary>
    public static string WishKey(MediaType mediaType, string externalId)
    {
        var kind = mediaType switch
        {
            MediaType.Serie => "series",
            MediaType.MusicArtist => "artists",
            MediaType.MusicAlbum => "albums",
            _ => "movies"
        };
        return $"{kind}-{externalId}";
    }

    public static MediaRequestStatus StatusOfFollow(bool isActive) =>
        isActive ? MediaRequestStatus.Approved : MediaRequestStatus.Pending;

    /// <summary>
    /// The state an account reads on its own request. The server having an artist says nothing of the
    /// albums that were asked for: the state of the request stays the one to show.
    /// </summary>
    public static MediaRequestStatus ShownStatus(MediaType mediaType, Guid? catalogMediaId, MediaRequestStatus status) =>
        catalogMediaId is not null && mediaType != MediaType.MusicArtist ? MediaRequestStatus.Available : status;

    // Whatever the order of the dates, the titles without a request come after the others.
    private static IOrderedEnumerable<T> Order<T>(IEnumerable<T> rows, MediaRequestsOrderingOption sort)
        where T : IMediaRequestListRow => sort switch
        {
            MediaRequestsOrderingOption.CreatedAsc => rows
                .OrderBy(r => r.Created is null)
                .ThenBy(r => r.Created)
                .ThenByDescending(r => r.WishCount),
            MediaRequestsOrderingOption.MostWanted => rows
                .OrderByDescending(r => r.WishCount)
                .ThenByDescending(r => r.Created),
            MediaRequestsOrderingOption.MostRequested => rows
                .OrderByDescending(r => r.RequesterCount)
                .ThenByDescending(r => r.WishCount)
                .ThenByDescending(r => r.Created),
            MediaRequestsOrderingOption.Title => rows
                .OrderBy(r => r.Title, StringComparer.InvariantCultureIgnoreCase)
                .ThenBy(r => r.ReleaseYear),
            _ => rows
                .OrderBy(r => r.Created is null)
                .ThenByDescending(r => r.Created)
                .ThenByDescending(r => r.WishCount)
        };

    private static MediaType FamilyOf(MediaType mediaType) => mediaType switch
    {
        MediaType.SerieSeason or MediaType.SerieEpisode => MediaType.Serie,
        MediaType.MusicTrack => MediaType.MusicAlbum,
        _ => mediaType
    };

    private static bool Contains(string? text, string search) =>
        text?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false;
}
