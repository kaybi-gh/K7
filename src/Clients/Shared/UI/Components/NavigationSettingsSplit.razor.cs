using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Shell of the Navigation settings: one index of the pages of cards, in the order of the
/// menu of the app, then the shortcuts. The same for the personal settings and for the server
/// defaults. Each page renders its own form as <see cref="ChildContent"/>.
/// </summary>
public partial class NavigationSettingsSplit
{
    private static readonly (string Section, string Icon)[] Entries =
    [
        (NavigationSettingsSections.Shortcuts, Phosphor.NavigationArrow)
    ];

    /// <summary>Sub-page being rendered, one of <see cref="NavigationSettingsSections"/>.</summary>
    [Parameter, EditorRequired] public string Section { get; set; } = NavigationSettingsSections.Shortcuts;

    /// <summary>True for the server defaults (admin), false for the personal settings.</summary>
    [Parameter] public bool Admin { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Second group of settings of the sub-page, in its own panel under the form.</summary>
    [Parameter] public RenderFragment? Extra { get; set; }

    [Parameter] public string ExtraTitle { get; set; } = "";

    /// <summary>Shows the second panel above the form instead of under it.</summary>
    [Parameter] public bool ExtraFirst { get; set; }

    private string BasePath => Admin ? NavigationSettingsSections.AdminBasePath : NavigationSettingsSections.SettingsBasePath;

    /// <summary>False on the bare index address, which shows the index alone on narrow screens and TV.</summary>
    private bool DetailOpen =>
        !string.Equals(CustomNavPath.From(Navigation), BasePath, StringComparison.OrdinalIgnoreCase);

    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    protected override void OnInitialized() => Navigation.LocationChanged += OnLocationChanged;

    private static string TitleKey(string section) => section switch
    {
        _ => "Shortcuts"
    };

    // A page that serves several addresses is not rendered again when only the address
    // changes, so the shell follows the address itself to open and close the sub-page.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);
}
