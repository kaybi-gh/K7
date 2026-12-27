namespace K7.Clients.Shared.UI.Components;

/// <summary><paramref name="Title"/> names an option that shows its icon alone.</summary>
public record ButtonGroupOption<TValue>(TValue Value, string? Label = null, string? Icon = null, string? Title = null);
