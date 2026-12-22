using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin;

/// <summary>Former addresses of admin pages: bookmarks and shortcuts land on the page that took over.</summary>
public partial class AdminMovedPages
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override void OnInitialized()
    {
        var path = CustomNavPath.From(Navigation);
        var isLinkPreviews = path.EndsWith("/link-previews", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/general", StringComparison.OrdinalIgnoreCase);

        Navigation.NavigateTo(
            isLinkPreviews
                ? AdminLinkPreviewsPanel.BasePath
                : $"{AdminVideoPlaybackSplit.BasePath}/{VideoSettingsSections.Transcoding}",
            replace: true);
    }
}
