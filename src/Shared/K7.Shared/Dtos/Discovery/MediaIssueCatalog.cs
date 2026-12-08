using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// The problems a user may report, by category, and which kind of media each one fits. The
/// client builds its dialog from it and the server refuses anything outside it, so both always
/// agree. A category or a problem is a short stable code; its text lives in the client.
/// </summary>
public static class MediaIssueCatalog
{
    public const int MaxCommentLength = 1000;
    public const int MaxNoteLength = 1000;
    public const int MaxTrackLabelLength = 200;

    public static class Categories
    {
        public const string Video = "video";
        public const string Audio = "audio";
        public const string Subtitles = "subtitles";
        public const string Metadata = "metadata";
        public const string Other = "other";
    }

    public static class Problems
    {
        public const string WrongMedia = "video.wrong-media";
        public const string DamagedPicture = "video.damaged";
        public const string Stutter = "video.stutter";
        public const string LowQuality = "video.low-quality";

        public const string WrongLanguage = "audio.wrong-language";
        public const string AudioOutOfSync = "audio.out-of-sync";
        public const string NoSound = "audio.no-sound";
        public const string DamagedSound = "audio.damaged";
        public const string WrongTrack = "audio.wrong-track";

        public const string SubtitlesMissing = "subtitles.missing";
        public const string SubtitlesOutOfSync = "subtitles.out-of-sync";
        public const string SubtitlesWrongLanguage = "subtitles.wrong-language";

        public const string WrongTitle = "metadata.wrong-title";
        public const string WrongPoster = "metadata.wrong-poster";
        public const string WrongEpisode = "metadata.wrong-episode";

        public const string ToRemove = "other.remove";
        public const string SomethingElse = "other.something-else";
    }

    /// <summary>The kinds of media a problem can be reported on: everything of the catalog.</summary>
    public static IReadOnlyList<MediaType> ReportableTypes { get; } =
    [
        MediaType.Movie,
        MediaType.Serie,
        MediaType.SerieSeason,
        MediaType.SerieEpisode,
        MediaType.MusicArtist,
        MediaType.MusicAlbum,
        MediaType.MusicTrack
    ];

    private static readonly string[] _other = [Problems.ToRemove, Problems.SomethingElse];

    /// <summary>The categories offered for a kind of media, in the order to show them, each with its problems.</summary>
    public static IReadOnlyList<(string Category, IReadOnlyList<string> Problems)> For(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie =>
        [
            (Categories.Video, [Problems.WrongMedia, Problems.DamagedPicture, Problems.Stutter, Problems.LowQuality]),
            (Categories.Audio, [Problems.WrongLanguage, Problems.AudioOutOfSync, Problems.NoSound]),
            (Categories.Subtitles, [Problems.SubtitlesMissing, Problems.SubtitlesOutOfSync, Problems.SubtitlesWrongLanguage]),
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster]),
            (Categories.Other, _other)
        ],
        MediaType.SerieEpisode =>
        [
            (Categories.Video, [Problems.WrongMedia, Problems.DamagedPicture, Problems.Stutter, Problems.LowQuality]),
            (Categories.Audio, [Problems.WrongLanguage, Problems.AudioOutOfSync, Problems.NoSound]),
            (Categories.Subtitles, [Problems.SubtitlesMissing, Problems.SubtitlesOutOfSync, Problems.SubtitlesWrongLanguage]),
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster, Problems.WrongEpisode]),
            (Categories.Other, _other)
        ],
        MediaType.Serie or MediaType.SerieSeason =>
        [
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster, Problems.WrongEpisode]),
            (Categories.Other, _other)
        ],
        MediaType.MusicTrack =>
        [
            (Categories.Audio, [Problems.WrongTrack, Problems.NoSound, Problems.DamagedSound]),
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster]),
            (Categories.Other, _other)
        ],
        MediaType.MusicAlbum =>
        [
            (Categories.Audio, [Problems.NoSound, Problems.DamagedSound]),
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster]),
            (Categories.Other, _other)
        ],
        MediaType.MusicArtist =>
        [
            (Categories.Metadata, [Problems.WrongTitle, Problems.WrongPoster]),
            (Categories.Other, _other)
        ],
        _ => []
    };

    /// <summary>The categories offered for a kind of media.</summary>
    public static IReadOnlyList<string> CategoriesFor(MediaType mediaType) => [.. For(mediaType).Select(c => c.Category)];

    /// <summary>The problems of one category for a kind of media. Empty when the category does not fit it.</summary>
    public static IReadOnlyList<string> ProblemsFor(MediaType mediaType, string? category) =>
        For(mediaType).FirstOrDefault(c => c.Category == category).Problems ?? [];

    /// <summary>The problem belongs to the category, and both fit the kind of media.</summary>
    public static bool IsAllowed(MediaType mediaType, string? category, string? problem) =>
        problem is not null && ProblemsFor(mediaType, category).Contains(problem);

    /// <summary>
    /// The reporter picks which track of the file the problem is about: sound or subtitles of
    /// a movie or an episode, which may have several of each.
    /// </summary>
    public static bool PicksTrack(MediaType mediaType, string? category) =>
        mediaType is MediaType.Movie or MediaType.SerieEpisode
        && category is Categories.Audio or Categories.Subtitles;

    /// <summary>The problem says nothing by itself: the reporter has to write what it is.</summary>
    public static bool RequiresComment(string? problem) => problem == Problems.SomethingElse;
}
