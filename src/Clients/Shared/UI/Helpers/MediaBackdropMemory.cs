namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The backdrop last seen for a media, by media id. A card leaves the one it knows when it is
/// opened, so the page of the media shows it at once instead of after the server answered.
/// </summary>
internal static class MediaBackdropMemory
{
    internal const int Capacity = 64;

    private static readonly Lock _lock = new();
    private static readonly Dictionary<Guid, string> _urls = [];
    private static readonly Queue<Guid> _order = new();

    public static void Remember(string? mediaId, string? url)
    {
        if (string.IsNullOrEmpty(url) || !Guid.TryParse(mediaId, out var id))
            return;

        lock (_lock)
        {
            if (!_urls.ContainsKey(id))
            {
                _order.Enqueue(id);
                if (_order.Count > Capacity)
                    _urls.Remove(_order.Dequeue());
            }

            _urls[id] = url;
        }
    }

    public static string? Find(string? mediaId)
    {
        if (!Guid.TryParse(mediaId, out var id))
            return null;

        lock (_lock)
            return _urls.GetValueOrDefault(id);
    }
}
