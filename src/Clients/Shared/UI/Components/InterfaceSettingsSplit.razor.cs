using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Shell of the Interface settings: one index (appearance, the pages of the app,
/// media cards, music player, video player) shared by the pages that edit them, the same for
/// the personal settings and for the server defaults. Theme songs have no entry: they are a
/// second panel of the media pages. Each page renders its own form as <see cref="ChildContent"/>.
/// </summary>
public partial class InterfaceSettingsSplit
{
    private bool _homeShown;
    private bool _discoverShown;

    /// <summary>Sub-page being rendered, one of <see cref="InterfaceSettingsSections"/>.</summary>
    [Parameter, EditorRequired] public string Section { get; set; } = InterfaceSettingsSections.Appearance;

    /// <summary>True for the server defaults (admin), false for the personal settings.</summary>
    [Parameter] public bool Admin { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Second group of settings of the sub-page, in its own panel under the form.</summary>
    [Parameter] public RenderFragment? Extra { get; set; }

    [Parameter] public string ExtraTitle { get; set; } = "";

    /// <summary>Shows the second panel above the form instead of under it.</summary>
    [Parameter] public bool ExtraFirst { get; set; }

    private string BasePath => Admin ? InterfaceSettingsSections.AdminBasePath : InterfaceSettingsSections.SettingsBasePath;

    private IEnumerable<(string Section, string Icon)> Entries
    {
        get
        {
            yield return (InterfaceSettingsSections.Appearance, Phosphor.Palette);
            if (_homeShown)
                yield return (InterfaceSettingsSections.Home, Phosphor.House);
            if (_discoverShown)
                yield return (InterfaceSettingsSections.Discover, Phosphor.Compass);
            yield return (InterfaceSettingsSections.MediaPages, Phosphor.Layout);
            yield return (InterfaceSettingsSections.Cards, Phosphor.Cards);
            yield return (InterfaceSettingsSections.AudioPlayer, Phosphor.MusicNotes);
            yield return (InterfaceSettingsSections.VideoPlayer, Phosphor.PlayCircle);
        }
    }

    private string ActiveTitle => Section == InterfaceSettingsSections.Appearance && Extra is not null
        ? L["Theme"] // The language has its own panel.
        : L[TitleKey(Section)];

    [Inject] private SettingsPageMemory Memory { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    /// <summary>False on the bare index address, which shows the index alone on narrow screens.</summary>
    private bool DetailOpen =>
        !string.Equals(CustomNavPath.From(Navigation), BasePath, StringComparison.OrdinalIgnoreCase);

    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    protected override async Task OnInitializedAsync()
    {
        Navigation.LocationChanged += OnLocationChanged;

        // The default of the server can be prepared before the page is turned on.
        if (Admin)
        {
            _homeShown = true;
            _discoverShown = true;
            return;
        }

        // A guest sets up how the app looks, not what its pages show.
        if (await FeatureAccess.GetRoleAsync() == Roles.Guest)
            return;

        _homeShown = true;

        // A page the account may not see is not offered; one it hid is, to show it again. The
        // page of Discover itself is on screen: its entry is there without waiting.
        _discoverShown = (await Memory.LoadAsync()).DiscoverAllowed ?? Section == InterfaceSettingsSections.Discover;
        _discoverShown = await Memory.RefreshDiscoverAllowedAsync();
    }

    private static string TitleKey(string section) => section switch
    {
        InterfaceSettingsSections.Home => "Home",
        InterfaceSettingsSections.Discover => "Discover",
        InterfaceSettingsSections.Cards => "Cards",
        InterfaceSettingsSections.MediaPages => "MediaPages",
        InterfaceSettingsSections.AudioPlayer => "AudioPlayer",
        InterfaceSettingsSections.VideoPlayer => "VideoPlayer",
        _ => "Appearance"
    };

    // A page that serves several addresses is not rendered again when only the address
    // changes, so the shell follows the address itself to open and close the sub-page.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);
}
