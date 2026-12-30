using System.Globalization;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The backdrop last seen for a media and its main color, by media id. A card leaves the one it
/// knows when it is opened, so the page of the media shows it at once instead of after the server answered. An
/// episode is also known by its place in the series: its page has no other id before the answer.
/// </summary>
internal static class MediaBackdropMemory
{
    internal const int Capacity = 64;

    private static readonly Lock _lock = new();
    private static readonly Dictionary<string, (string Url, string? Color)> _backdrops = [];
    private static readonly Queue<string> _order = new();
    private static volatile string? _onScreen;

    public static void Remember(string? mediaId, string? url, string? color = null)
    {
        if (Guid.TryParse(mediaId, out var id))
            Store(id.ToString("N"), url, color);
    }

    public static void RememberEpisode(string? serieId, int seasonNumber, int episodeNumber, string? url, string? color = null)
    {
        if (Guid.TryParse(serieId, out var id))
            Store(EpisodeKey(id, seasonNumber, episodeNumber), url, color);
    }

    /// <summary>The same, from the address of the page: a card of the home feed does not hold the numbers apart.</summary>
    public static void RememberEpisodePage(string? href, string? url, string? color = null)
    {
        var parts = href?.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts is ["series", var serieId, "seasons", var season, "episodes", var episode]
            && int.TryParse(season, CultureInfo.InvariantCulture, out var seasonNumber)
            && int.TryParse(episode, CultureInfo.InvariantCulture, out var episodeNumber))
            RememberEpisode(serieId, seasonNumber, episodeNumber, url, color);
    }

    /// <summary>What a card or the home banner knows of the page it opens.</summary>
    public static void RememberCard(MediaCardViewModel card, string? href)
    {
        switch (card)
        {
            // Blurred on the page: the sharp picture must not show first.
            case { SoftHeroBackdrop: true }:
                break;
            case { MediaType: MediaType.Movie or MediaType.Serie }:
                Remember(card.Id, card.BackdropUrl, card.BackdropColor);
                break;
            // The page of a season shows the picture of its series.
            case { MediaType: MediaType.SerieSeason } when Find(card.ParentId) is null:
                Remember(card.ParentId, card.BackdropUrl, card.BackdropColor);
                break;
            case { MediaType: MediaType.SerieEpisode }:
                RememberEpisodePage(href, card.BackdropUrl, card.BackdropColor);
                break;
            // Not an artist: its card only knows the portrait, and the page shows a wide picture when there is one.
            case { MediaType: MediaType.MusicAlbum }:
                Remember(card.Id, card.PictureUrl, card.BackdropColor);
                break;
        }
    }

    public static string? Find(string? mediaId) =>
        Guid.TryParse(mediaId, out var id) ? Read(id.ToString("N"))?.Url : null;

    /// <summary>The main color of that picture: the page opens on it instead of changing color.</summary>
    public static string? FindColor(string? mediaId) =>
        Guid.TryParse(mediaId, out var id) ? Read(id.ToString("N"))?.Color : null;

    public static string? FindEpisode(string? serieId, int seasonNumber, int episodeNumber) =>
        Guid.TryParse(serieId, out var id) ? Read(EpisodeKey(id, seasonNumber, episodeNumber))?.Url : null;

    public static string? FindEpisodeColor(string? serieId, int seasonNumber, int episodeNumber) =>
        Guid.TryParse(serieId, out var id) ? Read(EpisodeKey(id, seasonNumber, episodeNumber))?.Color : null;

    /// <summary>The home hero shows this picture now: the browser holds it, decoded or nearly.</summary>
    public static void SetOnScreen(string? url) => _onScreen = url;

    /// <summary>The page can paint this picture in its very first frame.</summary>
    public static bool IsOnScreen(string? url) => !string.IsNullOrEmpty(url) && url == _onScreen;

    /// <summary>The picture was on screen a moment ago: it is shown again without a fade.</summary>
    public static bool Contains(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        lock (_lock)
            return _backdrops.Values.Any(backdrop => backdrop.Url == url);
    }

    private static string EpisodeKey(Guid serieId, int seasonNumber, int episodeNumber) =>
        FormattableString.Invariant($"{serieId:N}/{seasonNumber}/{episodeNumber}");

    private static void Store(string key, string? url, string? color)
    {
        if (string.IsNullOrEmpty(url))
            return;

        lock (_lock)
        {
            if (!_backdrops.ContainsKey(key))
            {
                _order.Enqueue(key);
                if (_order.Count > Capacity)
                    _backdrops.Remove(_order.Dequeue());
            }

            _backdrops[key] = (url, color);
        }
    }

    private static (string Url, string? Color)? Read(string key)
    {
        lock (_lock)
            return _backdrops.TryGetValue(key, out var backdrop) ? backdrop : null;
    }
}
