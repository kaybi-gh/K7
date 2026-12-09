using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The tabs of the Discover page and of its row settings: movies, series and music. Music is
/// <see cref="MediaType.MusicAlbum"/>, which stands for the artists and for their albums.
/// </summary>
public static class DiscoverKinds
{
    public const string MoviesSegment = ExternalTitleRoutes.MovieKind;
    public const string SeriesSegment = ExternalTitleRoutes.SerieKind;
    public const string MusicSegment = "music";

    /// <summary>The kinds that are on, in the order the tabs show them.</summary>
    public static IReadOnlyList<MediaType> Available(bool movies, bool series, bool music)
    {
        var kinds = new List<MediaType>(3);
        if (movies)
            kinds.Add(MediaType.Movie);
        if (series)
            kinds.Add(MediaType.Serie);
        if (music)
            kinds.Add(MediaType.MusicAlbum);
        return kinds;
    }

    /// <summary>The name of a kind in an address and in the preferences of the device.</summary>
    public static string ToSegment(MediaType kind) => kind switch
    {
        MediaType.Serie => SeriesSegment,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicSegment,
        _ => MoviesSegment
    };

    /// <summary>Null when the text names no kind.</summary>
    public static MediaType? Parse(string? segment) => segment?.Trim().ToLowerInvariant() switch
    {
        MoviesSegment => MediaType.Movie,
        SeriesSegment => MediaType.Serie,
        MusicSegment => MediaType.MusicAlbum,
        _ => null
    };

    /// <summary>
    /// The first of <paramref name="candidates"/> that is on, else the first kind that is on.
    /// Null when no kind is on.
    /// </summary>
    public static MediaType? Resolve(IReadOnlyList<MediaType> available, params MediaType?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (candidate is { } kind && available.Contains(kind))
                return kind;
        }

        return available.Count > 0 ? available[0] : null;
    }
}
