namespace K7.Clients.Shared.UI.Components;

/// <param name="Label">Shown under the bar.</param>
/// <param name="Text">The value as it reads, on hover and focus.</param>
/// <param name="Caption">What the bar stands for in full, under the value. The label when there is none.</param>
public sealed record ChartBar(string Label, double Value, string? Text = null, string? Caption = null);
