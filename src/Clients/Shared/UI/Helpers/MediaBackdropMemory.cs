namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The backdrop last seen for a media, by media id. A card leaves the one it knows when it is
/// opened, so the page of the media shows it at once instead of after the server answered. An
/// episode is also known by its place in the series: its page has no other id before the answer.
/// </summary>
internal static class MediaBackdropMemory
{
    internal const int Capacity = 64;

    private static readonly Lock _lock = new();
    private static readonly Dictionary<string, string> _urls = [];
    private static readonly Queue<string> _order = new();

    public static void Remember(string? mediaId, string? url)
    {
        if (Guid.TryParse(mediaId, out var id))
            Store(id.ToString("N"), url);
    }

    public static void RememberEpisode(string? serieId, int seasonNumber, int episodeNumber, string? url)
    {
        if (Guid.TryParse(serieId, out var id))
            Store(EpisodeKey(id, seasonNumber, episodeNumber), url);
    }

    public static string? Find(string? mediaId) =>
        Guid.TryParse(mediaId, out var id) ? Read(id.ToString("N")) : null;

    public static string? FindEpisode(string? serieId, int seasonNumber, int episodeNumber) =>
        Guid.TryParse(serieId, out var id) ? Read(EpisodeKey(id, seasonNumber, episodeNumber)) : null;

    /// <summary>The picture was on screen a moment ago: it is shown again without a fade.</summary>
    public static bool Contains(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        lock (_lock)
            return _urls.ContainsValue(url);
    }

    private static string EpisodeKey(Guid serieId, int seasonNumber, int episodeNumber) =>
        FormattableString.Invariant($"{serieId:N}/{seasonNumber}/{episodeNumber}");

    private static void Store(string key, string? url)
    {
        if (string.IsNullOrEmpty(url))
            return;

        lock (_lock)
        {
            if (!_urls.ContainsKey(key))
            {
                _order.Enqueue(key);
                if (_order.Count > Capacity)
                    _urls.Remove(_order.Dequeue());
            }

            _urls[key] = url;
        }
    }

    private static string? Read(string key)
    {
        lock (_lock)
            return _urls.GetValueOrDefault(key);
    }
}
