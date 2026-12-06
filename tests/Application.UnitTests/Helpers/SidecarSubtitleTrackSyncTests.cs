using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Helpers;

[TestFixture]
public class SidecarSubtitleTrackSyncTests
{
    private static readonly string VideoPath = Path.Combine(Path.GetTempPath(), "movies", "Movie (2020).mkv");
    private static readonly string FrenchPath = Path.Combine(Path.GetTempPath(), "movies", "Movie (2020).fr.srt");
    private static readonly string EnglishPath = Path.Combine(Path.GetTempPath(), "movies", "Movie (2020).en.srt");

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private Guid _libraryId;
    private Guid _indexedFileId;
    private Guid _metadataId;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _libraryId = Guid.NewGuid();
        _indexedFileId = Guid.NewGuid();
        _metadataId = Guid.NewGuid();
        var groupId = Guid.NewGuid();

        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = Path.GetDirectoryName(VideoPath)!,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = _indexedFileId,
            LibraryId = _libraryId,
            Name = "Movie (2020)",
            Extension = ".mkv",
            Path = VideoPath,
            Hash = 1,
            Size = 1,
            FileMetadata = new VideoFileMetadata
            {
                Id = _metadataId,
                Container = "matroska",
                VideoBitrate = 5_000_000,
                VideoResolution = VideoResolutionIdentifier._1080p,
                Duration = TimeSpan.FromHours(2),
                SubtitleTracks =
                [
                    new SubtitleFileTrack { Index = 2, Codec = "subrip", Language = "en", IsTextBased = true }
                ]
            }
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task SyncAsync_ShouldAddSidecarTracks_WhenSubtitleFilesAppearNextToAKnownVideo()
    {
        var changed = await SyncAsync(FrenchPath, EnglishPath);

        changed.Should().Equal(_indexedFileId);
        var tracks = await LoadSubtitleTracksAsync();
        tracks.Should().HaveCount(3);
        tracks.Where(t => t.Source == SubtitleTrackSource.Sidecar).Select(t => t.ExternalPath)
            .Should().BeEquivalentTo([FrenchPath, EnglishPath]);
        tracks.Should().ContainSingle(t => t.Source == SubtitleTrackSource.Embedded && t.Index == 2);
    }

    [Test]
    public async Task SyncAsync_ShouldChangeNothing_WhenSubtitleFilesAreTheStoredOnes()
    {
        await SyncAsync(FrenchPath);
        var trackId = (await LoadSubtitleTracksAsync()).Single(t => t.IsExternal).Id;

        var changed = await SyncAsync(FrenchPath);

        changed.Should().BeEmpty();
        (await LoadSubtitleTracksAsync()).Single(t => t.IsExternal).Id.Should().Be(trackId);
    }

    [Test]
    public async Task SyncAsync_ShouldRemoveSidecarTracks_WhenSubtitleFilesAreGone()
    {
        await SyncAsync(FrenchPath, EnglishPath);

        var changed = await SyncAsync(EnglishPath);

        changed.Should().Equal(_indexedFileId);
        var tracks = await LoadSubtitleTracksAsync();
        tracks.Where(t => t.IsExternal).Select(t => t.ExternalPath).Should().Equal(EnglishPath);
        tracks.Should().ContainSingle(t => !t.IsExternal);
    }

    private async Task<IReadOnlyList<Guid>> SyncAsync(params string[] sidecarPaths)
    {
        var changed = await SidecarSubtitleTrackSync.SyncAsync(
            _context,
            _libraryId,
            [(_indexedFileId, VideoPath, sidecarPaths)],
            CancellationToken.None);
        _context.ChangeTracker.Clear();
        return changed;
    }

    private Task<List<SubtitleFileTrack>> LoadSubtitleTracksAsync() =>
        _context.FileTracks
            .AsNoTracking()
            .OfType<SubtitleFileTrack>()
            .Where(t => t.VideoFileMetadataId == _metadataId)
            .ToListAsync();
}
