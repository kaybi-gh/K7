using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Models;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Test helper: builds file evidence the same way the scan does, from a path and optional tags.
/// </summary>
internal static class MusicEvidenceBuilder
{
    public const string LibraryRoot = "/music";

    /// <summary>
    /// Evidence of a file under "/music/{artistFolder}/{albumFolder}/{fileName}".
    /// The path reading mirrors the scan: album folder then artist folder.
    /// </summary>
    public static MusicFileEvidence Track(
        string artistFolder,
        string albumFolder,
        string fileName,
        AudioTagData? tags = null,
        string? discFolder = null)
    {
        var directory = discFolder is null
            ? $"{LibraryRoot}/{artistFolder}/{albumFolder}"
            : $"{LibraryRoot}/{artistFolder}/{albumFolder}/{discFolder}";

        return MusicFileEvidence.Create(
            Guid.NewGuid(),
            $"{directory}/{fileName}.flac",
            fileName,
            discFolder ?? albumFolder,
            LibraryRoot,
            new MediaIdentification(StripTrackNumber(fileName))
            {
                AlbumName = albumFolder,
                ArtistName = artistFolder
            },
            tags);
    }

    /// <summary>Evidence of a file dropped directly in the library root.</summary>
    public static MusicFileEvidence RootTrack(string fileName, AudioTagData? tags = null) =>
        MusicFileEvidence.Create(
            Guid.NewGuid(),
            $"{LibraryRoot}/{fileName}.flac",
            fileName,
            "music",
            LibraryRoot,
            new MediaIdentification(fileName),
            tags);

    public static AudioTagData Tags(
        string? title = null,
        string? album = null,
        string? albumArtist = null,
        string? artist = null,
        int? track = null,
        int? disc = null,
        int? year = null,
        string? releaseGroupId = null,
        bool compilation = false,
        int? seconds = null) =>
        new()
        {
            Title = title,
            Album = album,
            AlbumArtists = albumArtist is null ? [] : [albumArtist],
            Artists = artist is null ? [] : [artist],
            TrackNumber = track,
            DiscNumber = disc,
            Year = year,
            MusicBrainzReleaseGroupId = releaseGroupId,
            IsCompilation = compilation,
            Duration = seconds is int s ? TimeSpan.FromSeconds(s) : null
        };

    private static string StripTrackNumber(string fileName)
    {
        var dash = fileName.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 && int.TryParse(fileName[..dash], out _) ? fileName[(dash + 3)..] : fileName;
    }
}
