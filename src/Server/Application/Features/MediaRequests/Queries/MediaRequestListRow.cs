using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries;

/// <summary>
/// The few columns the filters and the sort of a request list need. Every line is read as one of
/// these, and only the ones of the page are then read in full.
/// </summary>
internal sealed record MediaRequestListRow : IMediaRequestListRow
{
    /// <summary>The request, the follow or the problem. Empty for a title that is only wished.</summary>
    public Guid Id { get; init; }

    public required string Key { get; init; }
    public required RequestEntryKind Kind { get; init; }
    public required MediaType MediaType { get; init; }
    public string ExternalId { get; init; } = "";
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? Subtitle { get; init; }
    public MediaRequestStatus? Status { get; init; }
    public MediaIssueStatus? IssueStatus { get; init; }
    public DateTimeOffset? Created { get; init; }
    public int WishCount { get; init; }
    public int RequesterCount { get; init; }
    public IEnumerable<Guid> UserIds { get; init; } = [];
    public string? UserName { get; init; }

    public bool IsFollow { get; init; }
}
