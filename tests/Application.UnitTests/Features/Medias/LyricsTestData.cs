using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;

namespace K7.Server.Application.UnitTests.Features.Medias;

/// <summary>Seeds a music library with tracks for the online lyrics tests.</summary>
internal static class LyricsTestData
{
    public static async Task<Guid> AddLibraryAsync(
        ApplicationDbContext context,
        LibraryMediaType mediaType = LibraryMediaType.Music,
        bool lyricsAutoDownloadEnabled = false,
        bool lyricsDownloadEnabled = true)
    {
        var groupId = Guid.NewGuid();
        var libraryId = Guid.NewGuid();

        context.LibraryGroups.Add(new LibraryGroup
        {
            Id = groupId,
            Title = "Group",
            MediaType = mediaType
        });
        context.Libraries.Add(new Library
        {
            Id = libraryId,
            LibraryGroupId = groupId,
            Title = "Library",
            MediaType = mediaType,
            RootPath = Path.GetTempPath(),
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            LyricsDownloadEnabled = lyricsDownloadEnabled,
            LyricsAutoDownloadEnabled = lyricsAutoDownloadEnabled
        });

        await context.SaveChangesAsync();
        return libraryId;
    }

    public static async Task<MusicTrack> AddTrackAsync(
        ApplicationDbContext context,
        Guid libraryId,
        string title = "Wings",
        Action<MusicTrack>? configure = null)
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var album = new MusicAlbum { Title = "Fire Within", Artist = artist };
        var track = new MusicTrack { Title = title, SortTitle = title, Album = album, Artist = artist, TrackNumber = 1 };
        configure?.Invoke(track);

        context.Medias.AddRange(artist, album, track);
        await context.SaveChangesAsync();

        var fileName = $"{Guid.NewGuid():N}.flac";
        context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = libraryId,
            Path = $"/music/{fileName}",
            ParentDirectory = "Fire Within",
            Name = fileName,
            Extension = ".flac",
            Hash = 1,
            Size = 1,
            MediaId = track.Id,
            Identification = new MediaIdentification(title) { AlbumName = "Fire Within", ArtistName = "Birdy" },
            FileMetadata = new AudioFileMetadata
            {
                Id = Guid.NewGuid(),
                Container = "flac",
                Duration = TimeSpan.FromSeconds(221)
            }
        });
        await context.SaveChangesAsync();

        return track;
    }
}
