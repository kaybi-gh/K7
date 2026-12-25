using System.Text.Json.Serialization;
using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>What one line of a request list is: a request for a title, a reported problem or a wished title.</summary>
public enum RequestEntryKind
{
    Request,
    Problem,
    Wish
}

public enum MediaRequestsOrderingOption
{
    CreatedDesc,
    CreatedAsc,

    /// <summary>The titles most accounts keep in their wishes first.</summary>
    MostWanted,

    /// <summary>The requests the most accounts wait for first: what to fetch first when storage is short.</summary>
    MostRequested,
    Title
}

/// <summary>Filters and sort of the lists of requests: the one of the administrators and the one of an account.</summary>
public sealed record MediaRequestsPageRequest
{
    /// <summary>Only this line (<see cref="MediaRequestListEntryDto.Key"/>), whatever the filters.</summary>
    public string? Key { get; init; }

    public RequestEntryKind? Kind { get; init; }

    /// <summary>State of a request. Leaves the problems out.</summary>
    public MediaRequestStatus? Status { get; init; }

    /// <summary>State of a problem. Leaves the requests and the wishes out.</summary>
    public MediaIssueStatus? IssueStatus { get; init; }

    /// <summary>A season or an episode counts as its series, a track as its album.</summary>
    public MediaType? MediaType { get; init; }

    /// <summary>An account waiting for the request, or that reported the problem.</summary>
    public Guid? RequesterId { get; init; }

    /// <summary>Only what was sent in the last days.</summary>
    public int? PeriodDays { get; init; }

    /// <summary>Text looked up in the title, the artist and, for the administrators, the name of the requester.</summary>
    public string? Search { get; init; }

    public MediaRequestsOrderingOption Sort { get; init; }
}

/// <summary>What the filters and the sort of a request list read of a line.</summary>
public interface IMediaRequestListRow
{
    string Key { get; }
    RequestEntryKind Kind { get; }
    MediaType MediaType { get; }
    string Title { get; }
    int? ReleaseYear { get; }
    string? Subtitle { get; }
    MediaRequestStatus? Status { get; }
    MediaIssueStatus? IssueStatus { get; }

    /// <summary>Null for a title that is only wished.</summary>
    DateTimeOffset? Created { get; }

    int WishCount { get; }
    int RequesterCount { get; }

    /// <summary>Every account waiting for a request, the reporter of a problem, the author of a follow.</summary>
    IEnumerable<Guid> UserIds { get; }

    string? UserName { get; }
}

/// <summary>
/// One line of a request list: a request, the follow of a series, a reported problem, or a title
/// that is only wished (none of the three).
/// </summary>
public sealed record MediaRequestListEntryDto : IMediaRequestListRow
{
    /// <summary>What names the line in the address of its sheet.</summary>
    public required string Key { get; init; }

    public required MediaType MediaType { get; init; }
    public string ExternalId { get; init; } = "";
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? Subtitle { get; init; }
    public string? PosterUrl { get; init; }
    public MediaRequestStatus? Status { get; init; }

    /// <summary>Accounts that keep the title in their wishes, while the server does not have it.</summary>
    public int WishCount { get; init; }

    public MediaRequestDto? Request { get; init; }
    public MediaIssueDto? Issue { get; init; }
    public SerieFollowDto? SerieFollow { get; init; }

    [JsonIgnore]
    public RequestEntryKind Kind =>
        Issue is not null ? RequestEntryKind.Problem
        : Request is not null || SerieFollow is not null ? RequestEntryKind.Request
        : RequestEntryKind.Wish;

    [JsonIgnore]
    public DateTimeOffset? Created => Request?.Created ?? Issue?.Created ?? SerieFollow?.Created;

    [JsonIgnore]
    public MediaIssueStatus? IssueStatus => Issue?.Status;

    [JsonIgnore]
    public int RequesterCount => Request?.RequesterCount ?? 0;

    [JsonIgnore]
    public IEnumerable<Guid> UserIds =>
        Request is { Requesters.Count: > 0 } request ? request.Requesters.Select(r => r.UserId)
        : (Request?.RequestedByUserId ?? Issue?.ReportedByUserId ?? SerieFollow?.UserId) is { } userId ? [userId]
        : [];

    [JsonIgnore]
    public string? UserName => Request?.RequestedByName ?? Issue?.ReportedByName ?? SerieFollow?.UserName;
}

/// <summary>One page of a request list, with what is switched on.</summary>
public sealed record MediaRequestsPageDto
{
    public IReadOnlyList<MediaRequestListEntryDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public bool RequestsEnabled { get; init; }
    public bool IssuesEnabled { get; init; }

    /// <summary>Set by the client: a server without this page only listed its latest requests.</summary>
    [JsonIgnore]
    public bool Truncated { get; init; }

    /// <summary>Set by the client: false when the server has no such page, and the items are the whole list.</summary>
    [JsonIgnore]
    public bool FilteredByServer { get; init; }
}
