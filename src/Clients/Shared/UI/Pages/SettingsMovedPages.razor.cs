using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

/// <summary>Former addresses of settings pages: bookmarks and shortcuts land on the page that took over.</summary>
public partial class SettingsMovedPages
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override void OnInitialized() =>
        Navigation.NavigateTo(
            CustomNavPath.From(Navigation).Split('/')[^1].ToLowerInvariant() switch
            {
                "hidden" => VisibleContentSplit.HiddenPath,
                "home" => $"{InterfaceSettingsSections.SettingsBasePath}/{InterfaceSettingsSections.Home}",
                "discover" => $"{InterfaceSettingsSections.SettingsBasePath}/{InterfaceSettingsSections.Discover}",
                "navigation" => $"{NavigationSettingsSections.SettingsBasePath}/{NavigationSettingsSections.Shortcuts}",
                VideoSettingsSections.ThemeSongs => $"/settings/video-playback/{VideoSettingsSections.ThemeSongs}",
                _ => VisibleContentSplit.LibrariesPath
            },
            replace: true);
}
