using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Features.MusicIntelligence.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.MusicIntelligence;

[TestFixture]
public class MusicIntelligenceAnalysisScopeTests
{
    private static readonly DateTimeOffset Origin = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private Guid _groupId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options);
        _context.Database.EnsureCreated();

        _groupId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = _groupId, Title = "Music", MediaType = LibraryMediaType.Music });
        _context.SaveChanges();
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task OrderByLatestFileActivity_ShouldPutOldAlbumFirst_WhenFileAddedToIt()
    {
        var library = AddLibrary("Music");
        var oldAlbum = AddAlbum(library, "Old", Origin, fileCreated: Origin);
        var recentAlbum = AddAlbum(library, "Recent", Origin.AddDays(5), fileCreated: Origin.AddDays(5));
        AddTrackWithFile(library, oldAlbum, fileCreated: Origin.AddDays(10));
        await _context.SaveChangesAsync();

        var ordered = await _context.Medias.OfType<MusicAlbum>()
            .OrderByLatestFileActivity()
            .Select(a => a.Title)
            .ToListAsync();

        ordered.Should().Equal("Old", "Recent");
    }

    [Test]
    public async Task OrderByLatestFileActivity_ShouldKeepOrder_WhenOnlyMetadataChanged()
    {
        var library = AddLibrary("Music");
        var oldAlbum = AddAlbum(library, "Old", Origin, fileCreated: Origin);
        AddAlbum(library, "Recent", Origin.AddDays(5), fileCreated: Origin.AddDays(5));
        oldAlbum.LastModified = Origin.AddDays(10);
        oldAlbum.Overview = "Refreshed";
        await _context.SaveChangesAsync();

        var ordered = await _context.Medias.OfType<MusicAlbum>()
            .OrderByLatestFileActivity()
            .Select(a => a.Title)
            .ToListAsync();

        ordered.Should().Equal("Recent", "Old");
    }

    [Test]
    public async Task OrderByLatestFileActivity_ShouldPutAlbumFirst_WhenFileChangedOnDisk()
    {
        var library = AddLibrary("Music");
        var oldAlbum = AddAlbum(library, "Old", Origin, fileCreated: Origin);
        AddAlbum(library, "Recent", Origin.AddDays(5), fileCreated: Origin.AddDays(5));
        _context.IndexedFiles.Local.Single(f => f.MediaId == oldAlbum.Tracks[0].Id).LastWriteTimeUtc = Origin.AddDays(8);
        await _context.SaveChangesAsync();

        var first = await _context.Medias.OfType<MusicAlbum>()
            .OrderByLatestFileActivity()
            .Select(a => a.Title)
            .FirstAsync();

        first.Should().Be("Old");
    }

    [Test]
    public async Task CountRecentAlbumsAsync_ShouldCountAlbumsWithNewFiles_WhenSingleLibrary()
    {
        var library = AddLibrary("Music");
        var completed = AddAlbum(library, "Completed", Origin, fileCreated: Origin);
        AddAlbum(library, "Untouched", Origin, fileCreated: Origin);
        AddAlbum(library, "New", Origin.AddDays(3), fileCreated: Origin.AddDays(3));
        AddTrackWithFile(library, completed, fileCreated: Origin.AddDays(3));
        await _context.SaveChangesAsync();

        var count = await MusicIntelligenceAnalysisScope.CountRecentAlbumsAsync(_context, Origin.AddDays(1));

        count.Should().Be(2);
    }

    [Test]
    public async Task CountRecentAlbumsAsync_ShouldReturnZero_WhenNothingChanged()
    {
        var library = AddLibrary("Music");
        AddAlbum(library, "Untouched", Origin, fileCreated: Origin);
        await _context.SaveChangesAsync();

        var count = await MusicIntelligenceAnalysisScope.CountRecentAlbumsAsync(_context, Origin.AddDays(1));

        count.Should().Be(0);
    }

    [Test]
    public async Task CountRecentAlbumsAsync_ShouldReachSecondFolder_WhenChangesAreInIt()
    {
        var first = AddLibrary("A Music");
        var second = AddLibrary("B Music");
        AddAlbum(first, "First 1", Origin, fileCreated: Origin);
        AddAlbum(first, "First 2", Origin, fileCreated: Origin);
        AddAlbum(first, "First 3", Origin, fileCreated: Origin);
        AddAlbum(second, "Second old", Origin, fileCreated: Origin);
        AddAlbum(second, "Second new", Origin.AddDays(3), fileCreated: Origin.AddDays(3));
        await _context.SaveChangesAsync();

        var count = await MusicIntelligenceAnalysisScope.CountRecentAlbumsAsync(_context, Origin.AddDays(1));

        // AudioMuse joins the folders' newest lists: three albums of the first folder, then one.
        count.Should().Be(4);
    }

    [Test]
    public async Task HasFilesWaitingForAlbumAsync_ShouldBeTrue_WhenRecentMusicFileHasNoAlbum()
    {
        var library = AddLibrary("Music");
        _context.IndexedFiles.Add(CreateFile(library, mediaId: null, created: Origin.AddDays(2)));
        await _context.SaveChangesAsync();

        (await MusicIntelligenceAnalysisScope.HasFilesWaitingForAlbumAsync(_context, Origin.AddDays(1))).Should().BeTrue();
        (await MusicIntelligenceAnalysisScope.HasFilesWaitingForAlbumAsync(_context, Origin.AddDays(3))).Should().BeFalse();
    }

    [Test]
    public async Task HasFilesWaitingForAlbumAsync_ShouldBeFalse_WhenWaitingFileIsNotAudio()
    {
        var library = AddLibrary("Music");
        var clip = CreateFile(library, mediaId: null, created: Origin.AddDays(2));
        clip.Extension = ".MKV";
        _context.IndexedFiles.Add(clip);
        var song = CreateFile(library, mediaId: null, created: Origin.AddDays(2));
        song.Extension = ".FLAC";
        await _context.SaveChangesAsync();

        (await MusicIntelligenceAnalysisScope.HasFilesWaitingForAlbumAsync(_context, Origin.AddDays(1))).Should().BeFalse();

        _context.IndexedFiles.Add(song);
        await _context.SaveChangesAsync();

        (await MusicIntelligenceAnalysisScope.HasFilesWaitingForAlbumAsync(_context, Origin.AddDays(1))).Should().BeTrue();
    }

    private Library AddLibrary(string title)
    {
        var library = new Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = _groupId,
            Title = title,
            MediaType = LibraryMediaType.Music,
            RootPath = "/" + title,
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en"
        };
        _context.Libraries.Add(library);
        return library;
    }

    private MusicAlbum AddAlbum(Library library, string title, DateTimeOffset created, DateTimeOffset fileCreated)
    {
        var album = new MusicAlbum { Id = Guid.NewGuid(), Title = title, Created = created, LastModified = created };
        _context.Medias.Add(album);
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = album.Id, LibraryId = library.Id });
        AddTrackWithFile(library, album, fileCreated);
        return album;
    }

    private void AddTrackWithFile(Library library, MusicAlbum album, DateTimeOffset fileCreated)
    {
        var track = new MusicTrack
        {
            Id = Guid.NewGuid(),
            Title = "Song " + (album.Tracks.Count + 1),
            TrackNumber = album.Tracks.Count + 1,
            AlbumId = album.Id,
            Album = album,
            Created = fileCreated,
            LastModified = fileCreated
        };
        album.Tracks.Add(track);
        _context.Medias.Add(track);
        _context.IndexedFiles.Add(CreateFile(library, track.Id, fileCreated));
    }

    private static IndexedFile CreateFile(Library library, Guid? mediaId, DateTimeOffset created)
    {
        var name = Guid.NewGuid().ToString("N") + ".flac";
        return new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = library.Id,
            Path = library.RootPath + "/" + name,
            Name = name,
            Extension = ".flac",
            Hash = 1,
            Size = 1,
            MediaId = mediaId,
            Created = created,
            LastModified = created,
            LastWriteTimeUtc = created.AddYears(-1),
            Identification = new MediaIdentification("Song")
        };
    }
}
