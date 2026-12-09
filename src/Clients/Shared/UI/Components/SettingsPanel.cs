using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>One more group of settings of a sub-page of <see cref="K7SettingsSplit"/>, in its own panel.</summary>
/// <param name="Title">The title of the panel.</param>
/// <param name="Content">The settings of the group.</param>
/// <param name="TestId">The <c>data-testid</c> of the panel, if any.</param>
public sealed record SettingsPanel(string Title, RenderFragment Content, string? TestId = null);
