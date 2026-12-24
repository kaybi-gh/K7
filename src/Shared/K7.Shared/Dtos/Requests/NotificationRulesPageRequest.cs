namespace K7.Shared.Dtos.Requests;

/// <summary>Filters of the list of notification rules.</summary>
public sealed record NotificationRulesPageRequest
{
    /// <summary>Only this one.</summary>
    public Guid? Id { get; init; }

    public bool? IsEnabled { get; init; }

    /// <summary>Text looked up in the name.</summary>
    public string? Search { get; init; }
}
