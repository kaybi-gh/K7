using System.Text.Json;
using K7.Shared.Constants;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Names of the settings an account inherits from the server, as rows, links and lists refer to
/// them: the section of the API, then the JSON name of the setting.
/// </summary>
public static class SettingIds
{
    public static string VideoPlayer(string property) => Of(InheritedSettingsSectionNames.VideoPlayer, property);

    public static string AudioPlayer(string property) => Of(InheritedSettingsSectionNames.AudioPlayer, property);

    public static string VideoPolicy(string property) => Of(InheritedSettingsSectionNames.VideoPlaybackPolicy, property);

    public static string AudioPolicy(string property) => Of(InheritedSettingsSectionNames.AudioPlaybackPolicy, property);

    public static string Tracks(string property) => Of(InheritedSettingsSectionNames.TrackSelection, property);

    /// <param name="name">One of <see cref="InterfaceSettingNames"/>.</param>
    public static string Interface(string name) => $"{InheritedSettingsSectionNames.Interface}.{name}";

    /// <param name="section">One of <see cref="InheritedSettingsSectionNames"/>.</param>
    /// <param name="property">Name of the setting, as the DTO or the JSON writes it.</param>
    public static string Of(string section, string property) =>
        $"{section}.{JsonNamingPolicy.CamelCase.ConvertName(property)}";

    /// <summary>Element id of the row of a setting.</summary>
    public static string Anchor(string settingId) => $"setting-{settingId}";

    /// <summary>The row the current address points at, or null.</summary>
    public static string? TargetOf(NavigationManager navigation)
    {
        var fragment = new Uri(navigation.Uri).Fragment.TrimStart('#');
        return fragment.StartsWith(Anchor(""), StringComparison.Ordinal) ? Uri.UnescapeDataString(fragment) : null;
    }
}
