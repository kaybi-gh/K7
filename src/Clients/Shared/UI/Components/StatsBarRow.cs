namespace K7.Clients.Shared.UI.Components;

/// <param name="Value">Length of the bar.</param>
/// <param name="Text">What the row says of that value: "2 movies", "2 of 6 episodes".</param>
public sealed record StatsBarRow(string Name, double Value, string Text, string? Href = null, Guid? UserId = null, string? ImageUrl = null);
