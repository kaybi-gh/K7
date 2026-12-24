using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Requests;

/// <summary>Filters and sort of the list of public shares.</summary>
public sealed record MediaSharesPageRequest
{
    /// <summary>Administrators only: the shares of every user.</summary>
    public bool All { get; init; }

    public Guid? CreatorId { get; init; }
    public MediaShareStatus? Status { get; init; }
    public MediaType? MediaType { get; init; }

    /// <summary>Text looked up in the label, the media, what holds it and the creator.</summary>
    public string? Search { get; init; }

    public MediaSharesOrderingOption Sort { get; init; }
}

public enum MediaSharesOrderingOption
{
    CreatedDesc,
    CreatedAsc,
    LastAccessedDesc
}
