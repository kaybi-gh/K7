using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Requests;

/// <summary>Filters and sort of the list of the public retrospective links of every user.</summary>
public sealed record RetrospectiveLinksPageRequest
{
    /// <summary>Only this link.</summary>
    public Guid? Id { get; init; }

    public Guid? UserId { get; init; }
    public RetrospectiveLinkStatus? Status { get; init; }

    /// <summary>The name of the owner, or a year of the period.</summary>
    public string? Search { get; init; }

    public RetrospectiveLinksOrderingOption Sort { get; init; }
}

public enum RetrospectiveLinksOrderingOption
{
    CreatedDesc,
    CreatedAsc,
    LastAccessedDesc
}
