namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Pairs each personal settings page with the admin page that holds its server defaults, so a
/// page can link to its counterpart and keep the sub-page that is open.
/// </summary>
public static class SettingsMirror
{
    private readonly record struct Pair(string Settings, string Admin, string? ToAdminKey, string? ToSettingsKey);

    private static readonly Pair[] Pairs =
    [
        new("/settings/interface", "/admin/interface", null, null),
        new("/settings/navigation", "/admin/navigation", null, null),
        new("/settings/audio-player", "/admin/audio-playback", null, null),
        new("/settings/video-playback", "/admin/video-playback", null, null),
        new("/settings/content/libraries", "/admin/libraries", "ToLibraries", null),
        new("/settings/scrobbling", "/admin/scrobbling", "ToScrobbling", null),
        new("/settings/device/troubleshooting", "/admin/reports", "ToReceivedReports", "ToSendReport")
    ];

    /// <summary>
    /// Counterpart of <paramref name="path"/> (base-relative, starting with a slash), or null
    /// when the page has none. <paramref name="toAdmin"/> tells which side the link leads to.
    /// </summary>
    public static string? GetCounterpart(string path, out bool toAdmin)
    {
        foreach (var pair in Pairs)
        {
            if (TrySwap(path, pair.Settings, pair.Admin, out var adminPath))
            {
                toAdmin = true;
                return adminPath;
            }

            if (TrySwap(path, pair.Admin, pair.Settings, out var settingsPath))
            {
                toAdmin = false;
                return settingsPath;
            }
        }

        toAdmin = false;
        return null;
    }

    /// <summary>
    /// Resource key for the link label, or null when the shared wording applies.
    /// </summary>
    public static string? GetLabelKey(string path, bool toAdmin)
    {
        foreach (var pair in Pairs)
        {
            var from = toAdmin ? pair.Settings : pair.Admin;
            if (path.Equals(from, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase))
                return toAdmin ? pair.ToAdminKey : pair.ToSettingsKey;
        }

        return null;
    }

    private static bool TrySwap(string path, string from, string to, out string result)
    {
        if (path.Equals(from, StringComparison.OrdinalIgnoreCase))
        {
            result = to;
            return true;
        }

        if (path.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase))
        {
            result = to + path[from.Length..];
            return true;
        }

        result = "";
        return false;
    }
}
