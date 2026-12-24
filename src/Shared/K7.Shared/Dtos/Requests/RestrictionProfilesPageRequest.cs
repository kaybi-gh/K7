namespace K7.Shared.Dtos.Requests;

/// <summary>Filters of the list of content restriction profiles.</summary>
public sealed record RestrictionProfilesPageRequest
{
    /// <summary>Only this one.</summary>
    public Guid? Id { get; init; }

    /// <summary>True for the profiles accounts have, false for the ones nobody has.</summary>
    public bool? InUse { get; init; }

    /// <summary>Text looked up in the name and the description.</summary>
    public string? Search { get; init; }
}
