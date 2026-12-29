using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin;

/// <summary>Former addresses of admin pages: bookmarks and shortcuts land on the page that took over.</summary>
public partial class AdminMovedPages
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override void OnInitialized() =>
        Navigation.NavigateTo(
            CustomNavPath.From(Navigation).Split('/')[^1].ToLowerInvariant() switch
            {
                "link-previews" or "general" => AdminLinkPreviewsPanel.BasePath,
                "home" => $"{InterfaceSettingsSections.AdminBasePath}/{InterfaceSettingsSections.Home}",
                "discover" => AdminDiscoverRowsPanel.BasePath,
                "navigation" => $"{NavigationSettingsSections.AdminBasePath}/{NavigationSettingsSections.Shortcuts}",
                VideoSettingsSections.ThemeSongs => $"/admin/video-playback/{VideoSettingsSections.ThemeSongs}",
                _ => "/admin/transcoding"
            },
            replace: true);
}
