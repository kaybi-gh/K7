using K7.Server.Application.Helpers;
using K7.Server.Domain.Models;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Everything known about one audio file before identification: what its tags say and what
/// its path says, kept side by side. Neither source overwrites the other.
/// </summary>
public sealed record MusicFileEvidence
{
    public required Guid FileId { get; init; }
    public required string Path { get; init; }

    /// <summary>Album folder, with a trailing "Disc N" / "CD2" level folded into its parent.</summary>
    public required string AlbumDirectory { get; init; }

    /// <summary>True when the file sits directly in the library root (no album folder).</summary>
    public bool IsAtLibraryRoot { get; init; }

    public string? TagAlbum { get; init; }
    public string? TagAlbumArtist { get; init; }
    public IReadOnlyList<string> TagArtists { get; init; } = [];
    public string? TagTitle { get; init; }
    public int? TagYear { get; init; }
    public bool IsCompilation { get; init; }

    public string? MusicBrainzReleaseId { get; init; }
    public string? MusicBrainzReleaseGroupId { get; init; }
    public string? MusicBrainzAlbumArtistId { get; init; }
    public string? MusicBrainzArtistId { get; init; }

    public string? PathAlbum { get; init; }
    public string? PathArtist { get; init; }
    public string? PathTitle { get; init; }
    public int? PathYear { get; init; }

    public int? DiscNumber { get; init; }
    public int? TrackNumber { get; init; }
    public TimeSpan? Duration { get; init; }

    /// <summary>Usable track title: sanitized tag first, filename otherwise.</summary>
    public string? Title => TagTitle ?? PathTitle;

    /// <summary>
    /// Builds the evidence of a file from its path identification and its raw tags.
    /// Placeholder tag values are dropped here so they never reach the consensus.
    /// </summary>
    /// <param name="fileId">Indexed file id.</param>
    /// <param name="path">Full file path.</param>
    /// <param name="fileName">File name without extension.</param>
    /// <param name="parentDirectory">Name of the folder that holds the file.</param>
    /// <param name="libraryRoot">Library root path, used to spot files without album folder.</param>
    /// <param name="pathIdentification">What the path alone says (album, artist, title, year).</param>
    /// <param name="tags">Raw tags, null when unreadable.</param>
    public static MusicFileEvidence Create(
        Guid fileId,
        string path,
        string? fileName,
        string? parentDirectory,
        string? libraryRoot,
        MediaIdentification? pathIdentification,
        AudioTagData? tags)
    {
        var albumDirectory = ResolveAlbumDirectory(path, parentDirectory);

        var (disc, track) = MusicDiscTrackParser.Resolve(
            tags?.DiscNumber,
            tags?.TrackNumber,
            fileName,
            parentDirectory);

        return new MusicFileEvidence
        {
            FileId = fileId,
            Path = path,
            AlbumDirectory = albumDirectory,
            IsAtLibraryRoot = libraryRoot is not null && SamePath(albumDirectory, libraryRoot),
            TagAlbum = MusicTagSanitizer.CleanAlbum(tags?.Album),
            TagAlbumArtist = MusicTagSanitizer.CleanArtist(tags?.AlbumArtists.FirstOrDefault()),
            TagArtists = (tags?.Artists ?? [])
                .Select(MusicTagSanitizer.CleanArtist)
                .Where(static a => a is not null)
                .Select(static a => a!)
                .ToList(),
            TagTitle = MusicTagSanitizer.CleanTitle(tags?.Title),
            TagYear = tags?.Year,
            IsCompilation = tags?.IsCompilation ?? false,
            MusicBrainzReleaseId = NullIfBlank(tags?.MusicBrainzReleaseId),
            MusicBrainzReleaseGroupId = NullIfBlank(tags?.MusicBrainzReleaseGroupId),
            MusicBrainzAlbumArtistId = NullIfBlank(tags?.MusicBrainzAlbumArtistId),
            MusicBrainzArtistId = NullIfBlank(tags?.MusicBrainzArtistId),
            PathAlbum = MusicTagSanitizer.CleanAlbum(pathIdentification?.AlbumName),
            PathArtist = MusicTagSanitizer.CleanArtist(pathIdentification?.ArtistName),
            PathTitle = MusicTagSanitizer.CleanTitle(pathIdentification?.Title),
            PathYear = pathIdentification?.ReleaseYear?.Year,
            DiscNumber = disc ?? pathIdentification?.DiscNumber,
            TrackNumber = track ?? pathIdentification?.TrackNumber,
            Duration = tags?.Duration
        };
    }

    /// <summary>
    /// Identification stored on the indexed file: the track as this file describes it, under the
    /// album name and artist agreed on by its whole group, so every file of an album carries the
    /// same album identity whatever its own tags say.
    /// </summary>
    public MediaIdentification ToIdentification(MusicAlbumLocalEvidence album, string fallbackTitle) =>
        new(Title ?? fallbackTitle)
        {
            AlbumName = album.AlbumName,
            ArtistName = album.AlbumArtist,
            ReleaseYear = album.Year is int year and > 0 and < 10000 ? new DateOnly(year, 1, 1) : null,
            TrackNumber = TrackNumber,
            DiscNumber = DiscNumber
        };

    /// <summary>
    /// Album folder of a file, forward slashes, no trailing slash. A "Disc N" / "CD2" parent
    /// folder is folded into the folder above it.
    /// </summary>
    public static string ResolveAlbumDirectory(string path, string? parentDirectory)
    {
        var directory = DirectoryOf(path);
        if (MusicDiscTrackParser.TryParseDiscFromDirectory(parentDirectory) is null)
            return directory;

        var above = DirectoryOf(directory);
        return above.Length == 0 ? directory : above;
    }

    private static string DirectoryOf(string path)
    {
        var normalized = path.Replace('\\', '/').TrimEnd('/');
        var slash = normalized.LastIndexOf('/');
        return slash <= 0 ? string.Empty : normalized[..slash];
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(
            left.Replace('\\', '/').TrimEnd('/'),
            right.Replace('\\', '/').TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase);

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// One local track as the candidate scorer sees it.
/// </summary>
/// <param name="Title">Usable title, null when neither tag nor filename gives one.</param>
/// <param name="DiscNumber">Disc number, null when unknown.</param>
/// <param name="TrackNumber">Track number, null when unknown.</param>
/// <param name="Duration">Audio duration, null when unknown.</param>
/// <param name="FilePath">Source file, used as a stable tie-breaker between tracks.</param>
public sealed record MusicLocalTrack(
    string? Title,
    int? DiscNumber,
    int? TrackNumber,
    TimeSpan? Duration,
    string FilePath);

/// <summary>
/// What a folder of audio files says about its album, after consensus across all its files.
/// Tag and folder readings are both kept so each can be tested against the provider.
/// </summary>
public sealed record MusicAlbumLocalEvidence
{
    /// <summary>Retained album name: tag consensus first, folder name otherwise.</summary>
    public string? AlbumName { get; init; }

    /// <summary>Retained album artist. "Various Artists" for a compilation.</summary>
    public string? AlbumArtist { get; init; }

    public int? Year { get; init; }
    public bool IsCompilation { get; init; }

    public string? TagAlbum { get; init; }
    public string? TagAlbumArtist { get; init; }

    /// <summary>Album artist read from tags only: the explicit tag, else derived from the track artists.</summary>
    public string? TagDerivedAlbumArtist { get; init; }

    /// <summary>Year voted across the tags only.</summary>
    public int? TagYear { get; init; }

    public string? FolderAlbum { get; init; }
    public string? FolderArtist { get; init; }

    /// <summary>True when tags and folder name clearly describe different albums.</summary>
    public bool TagsAndFolderDisagree { get; init; }

    public string? MusicBrainzReleaseId { get; init; }
    public string? MusicBrainzReleaseGroupId { get; init; }
    public string? MusicBrainzAlbumArtistId { get; init; }

    public IReadOnlyList<MusicLocalTrack> Tracks { get; init; } = [];

    public int DiscCount { get; init; } = 1;
}

/// <summary>
/// Files that form one album, with the evidence agreed on by those files.
/// </summary>
public sealed record MusicAlbumGroup(
    IReadOnlyList<MusicFileEvidence> Files,
    MusicAlbumLocalEvidence Evidence);
