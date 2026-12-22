using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Addresses and sub-page keys of the Interface settings (personal and admin): how the app looks
/// and what its pages show. The ways to reach them are in <see cref="NavigationSettingsSections"/>.
/// </summary>
public static class InterfaceSettingsSections
{
    public const string SettingsBasePath = "/settings/interface";
    public const string AdminBasePath = "/admin/interface";

    public const string Appearance = "appearance";
    public const string Home = "home";
    public const string Discover = "discover";
    public const string Cards = "cards";
    public const string MediaPages = "media-pages";
    public const string AudioPlayer = "music-player";
    public const string VideoPlayer = "video-player";
    public const string ThemeSongs = "theme-songs";

    /// <summary>The sub-page key at the end of the current address, or null on another address.</summary>
    public static string? Current(NavigationManager navigation)
    {
        var path = CustomNavPath.From(navigation);
        foreach (var section in (string[])[Appearance, Home, Discover, Cards, MediaPages, AudioPlayer, VideoPlayer, ThemeSongs])
        {
            if (path.EndsWith("/" + section, StringComparison.OrdinalIgnoreCase))
                return section;
        }

        return null;
    }

    /// <summary>True when the current address is the theme songs sub-page.</summary>
    public static bool IsThemeSongs(NavigationManager navigation) =>
        CustomNavPath.From(navigation).EndsWith("/" + ThemeSongs, StringComparison.OrdinalIgnoreCase);
}
