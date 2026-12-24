namespace K7.Shared.Dtos.Requests;

/// <summary>Filters of the list of the scrobbling accounts of a user.</summary>
public sealed record ScrobblerAccountsPageRequest
{
    /// <summary>Only this one.</summary>
    public Guid? Id { get; init; }

    public bool? IsEnabled { get; init; }

    /// <summary>Text looked up in the name and the service.</summary>
    public string? Search { get; init; }
}
