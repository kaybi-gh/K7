using K7.Clients.Shared.Services;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Draws a page again when the appearance changes, here or on another device of the user. The
/// layout does not do it: Blazor skips a page whose parameters are the same. To put on each
/// page that reads the settings of its kind.
/// </summary>
public sealed class AppearanceWatch : ComponentBase, IDisposable
{
    [Inject] private ThemeService ThemeService { get; set; } = default!;

    /// <summary>Raised after a change. The page that handles it is drawn again, even with nothing to do.</summary>
    [Parameter, EditorRequired] public EventCallback OnChange { get; set; }

    protected override void OnInitialized() => ThemeService.ThemeOnChange += OnThemeChanged;

    public void Dispose() => ThemeService.ThemeOnChange -= OnThemeChanged;

    private void OnThemeChanged() => InvokeAsync(OnChange.InvokeAsync).FireAndForget();
}
