using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Layout;

public partial class SettingsLayout
{
    private static readonly string[] ExperienceRoutes =
    [
        "/settings/general",
        "/settings/interface",
        "/settings/home-layout",
        "/settings/navigation",
        "/settings/audio-player",
        "/settings/video-playback",
        "/settings/content",
        "/settings/offline"
    ];
    private static readonly string[] IntegrationRoutes = ["/settings/external-clients", "/settings/scrobbling"];
    private static readonly string[] SocialRoutes =
    [
        "/settings/social",
        "/settings/syncplay",
        "/settings/shared-profiles",
        "/settings/viewing-groups"
    ];

    [Inject] private IUserAdminService UserService { get; set; } = default!;

    [Inject] private SettingsPageMemory Memory { get; set; } = default!;

    private bool _isGuest;

    protected override async Task OnInitializedAsync()
    {
        var me = await UserService.GetCurrentUserAsync();
        if (me is not null)
        {
            _isGuest = me.IsGuest;
        }

        // Known by the time the display settings open: their index does not move.
        if (!_isGuest && (await Memory.LoadAsync()).DiscoverAllowed is null)
            await Memory.RefreshDiscoverAllowedAsync();
    }
}
