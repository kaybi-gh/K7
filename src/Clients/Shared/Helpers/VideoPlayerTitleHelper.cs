using System.Text.RegularExpressions;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Clients.Shared.Helpers;

/// <summary>What the video player writes at its top: the title, and under it a smaller line.</summary>
public sealed record VideoPlayerTitle(string Main, string? Detail)
{
    private const int LongLength = 60;

    /// <summary>Written smaller, so that it fits in its two lines.</summary>
    public bool IsLong => Main.Length > LongLength;
}

/// <summary>
/// The title of a video travels as one text (remote control, SyncPlay, external player).
/// <see cref="Split"/> gives back its parts to the players that write it on two lines.
/// </summary>
public static partial class VideoPlayerTitleHelper
{
    // A middle dot: unlike a hyphen, it is not found inside the names of series.
    private const string Separator = " \u00B7 ";

    public static string FormatMovie(string? title, int? releaseYear)
    {
        if (string.IsNullOrWhiteSpace(title))
            return releaseYear is int year ? $"({year})" : string.Empty;

        return releaseYear is int y ? $"{title} ({y})" : title;
    }

    public static string FormatMovie(MovieDto movie) =>
        FormatMovie(movie.Title, movie.ReleaseDate?.Year);

    public static string FormatEpisode(
        string? serieName,
        string? episodeTitle,
        int seasonNumber,
        int episodeNumber)
    {
        var code = $"S{seasonNumber:D2}E{episodeNumber:D2}";
        var names = string.Join(Separator, new[] { serieName, episodeTitle }.Where(name => !string.IsNullOrWhiteSpace(name)));

        return names.Length == 0 ? code : $"{names} ({code})";
    }

    public static string FormatEpisode(SerieEpisodeDto episode) =>
        FormatEpisode(episode.SerieTitle, episode.Title, episode.SeasonNumber, episode.EpisodeNumber);

    public static string FormatEpisode(LiteSerieEpisodeDto episode) =>
        FormatEpisode(episode.SerieTitle, episode.Title, episode.SeasonNumber, episode.EpisodeNumber);

    public static string FormatFromMedia(MediaDto media) => media switch
    {
        MovieDto movie => FormatMovie(movie),
        SerieEpisodeDto episode => FormatEpisode(episode),
        _ => media.Title ?? string.Empty
    };

    /// <summary>
    /// A series, an episode and "(S01E02)" give the episode, then the series and the code. "Movie (2012)" gives
    /// the movie, then the year. Any other text is a title alone.
    /// </summary>
    public static VideoPlayerTitle Split(string? title)
    {
        var text = title?.Trim() ?? string.Empty;
        if (TitleWithDetail().Match(text) is not { Success: true } match)
            return new VideoPlayerTitle(text, null);

        var name = match.Groups["name"].Value;
        var detail = match.Groups["detail"].Value;
        var separator = detail[0] == 'S' ? name.IndexOf(Separator, StringComparison.Ordinal) : -1;

        return separator < 0
            ? new VideoPlayerTitle(name, detail)
            : new VideoPlayerTitle(name[(separator + Separator.Length)..], name[..separator] + Separator + detail);
    }

    [GeneratedRegex(@"^(?<name>.+) \((?<detail>S\d{2,}E\d{2,}|\d{4})\)$", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TitleWithDetail();
}
