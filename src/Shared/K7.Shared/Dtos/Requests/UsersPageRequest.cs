namespace K7.Shared.Dtos.Requests;

/// <summary>Filters and sort of the list of accounts.</summary>
public sealed record UsersPageRequest
{
    /// <summary>Only these accounts.</summary>
    public IReadOnlyList<Guid>? Ids { get; init; }

    public string? Role { get; init; }
    public bool? IsActive { get; init; }

    /// <summary>Only the accounts that did not use the server for this many days.</summary>
    public int? InactiveDays { get; init; }

    /// <summary>Text looked up in the names and the email.</summary>
    public string? Search { get; init; }

    public UsersOrderingOption Sort { get; init; }
}

public enum UsersOrderingOption
{
    CreatedAsc,
    CreatedDesc,
    Name,
    LastSeenDesc
}
