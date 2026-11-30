using System.Globalization;
using System.Text.RegularExpressions;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Query-string helper for the HLS master <c>AudioTrackTranscodings</c> parameter.
/// </summary>
public static class HlsManifestUrl
{
    public static string WithAudioTrackTranscodings(string baseUrl, IReadOnlyDictionary<int, string> transcodings)
    {
        var url = StripQueryKey(baseUrl, "AudioTrackTranscodings");
        if (transcodings.Count == 0)
            return url;

        var value = string.Join(
            ",",
            transcodings.OrderBy(kv => kv.Key)
                .Select(kv => $"{kv.Key.ToString(CultureInfo.InvariantCulture)}:{kv.Value}"));

        var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{url}{separator}AudioTrackTranscodings={Uri.EscapeDataString(value)}";
    }

    public static bool HasLadderAll(string? url) =>
        !string.IsNullOrEmpty(url)
        && url.Contains("Ladder=all", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Asks a new server for every rung. An old server ignores the parameter and
    /// still returns the single variant for Quality.
    /// </summary>
    public static string WithLadderAll(string url)
    {
        if (string.IsNullOrEmpty(url) || HasLadderAll(url))
            return url;

        var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{url}{separator}Ladder=all";
    }

    public static string WithoutLadder(string url) =>
        string.IsNullOrEmpty(url) ? url : StripQueryKey(url, "Ladder");

    public static string WithLadderIfHls(string url, string? mimeType)
    {
        if (!StreamingSourceKind.IsHls(mimeType, url))
            return WithoutLadder(url);

        // Mime can say HLS while the URL is still a direct file. Do not decorate that.
        if (!StreamingSourceKind.IsHls(null, url))
            return url;

        return WithLadderAll(url);
    }

    private static string StripQueryKey(string baseUrl, string key)
    {
        var pattern = $@"(?<=[?&]){Regex.Escape(key)}=[^&]*&?";
        var stripped = Regex.Replace(baseUrl, pattern, "", RegexOptions.IgnoreCase);
        return stripped.TrimEnd('?', '&');
    }
}
