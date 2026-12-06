using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.IndexedFiles.Commands.CreateFileMetadatas;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Commands;

[TestFixture]
public class CreateFileMetadatasCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IMediaAnalysisService _mediaAnalysis = null!;
    private CreateFileMetadatasCommandHandler _handler = null!;
    private string _folder = null!;
    private string _mediaFilePath = null!;
    private Guid _indexedFileId;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _folder = Path.Combine(Path.GetTempPath(), "k7-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _mediaFilePath = Path.Combine(_folder, "Movie (2020).mkv");
        await File.WriteAllBytesAsync(_mediaFilePath, [0x00]);

        _indexedFileId = Guid.NewGuid();
        var libraryId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        _context.Libraries.Add(new Library
        {
            Id = libraryId,
            LibraryGroupId = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = _folder,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = _indexedFileId,
            LibraryId = libraryId,
            Name = "Movie (2020)",
            Extension = ".mkv",
            Path = _mediaFilePath,
            Hash = 1,
            Size = 1
        });
        await _context.SaveChangesAsync();

        _mediaAnalysis = Substitute.For<IMediaAnalysisService>();
        _mediaAnalysis.GetVideoFileMetadataAsync(_mediaFilePath, Arg.Any<CancellationToken>())
            .Returns(_ => new VideoFileMetadata
            {
                Id = Guid.NewGuid(),
                Container = "matroska",
                VideoBitrate = 5_000_000,
                VideoResolution = VideoResolutionIdentifier._1080p,
                Duration = TimeSpan.FromHours(2),
                SubtitleTracks =
                [
                    new SubtitleFileTrack { Index = 2, Codec = "subrip", Language = "en", IsTextBased = true }
                ]
            });

        _handler = new CreateFileMetadatasCommandHandler(
            _context,
            _mediaAnalysis,
            Substitute.For<ISender>(),
            Substitute.For<ILibraryNotifier>(),
            NullLogger<CreateFileMetadatasCommandHandler>.Instance);
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public async Task Handle_ShouldStoreOnlyTheTracksOfTheFile_WhenNoSubtitleFileIsNextToTheVideo()
    {
        await HandleAsync();

        var tracks = await LoadSubtitleTracksAsync();
        tracks.Should().ContainSingle();
        tracks[0].Index.Should().Be(2);
        tracks[0].Source.Should().Be(SubtitleTrackSource.Embedded);
        tracks[0].ExternalPath.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldAddSidecarTracks_WhenSubtitleFilesAreNextToTheVideo()
    {
        var sidecarPath = Path.Combine(_folder, "Movie (2020).fr.forced.srt");
        await File.WriteAllTextAsync(sidecarPath, "1\n00:00:01,000 --> 00:00:02,000\nSalut\n");
        await File.WriteAllTextAsync(Path.Combine(_folder, "Another movie.srt"), "");

        await HandleAsync();

        var tracks = await LoadSubtitleTracksAsync();
        tracks.Should().HaveCount(2);
        tracks.Should().ContainSingle(t => t.Source == SubtitleTrackSource.Embedded && t.Index == 2);
        var sidecar = tracks.Single(t => t.Source == SubtitleTrackSource.Sidecar);
        sidecar.ExternalPath.Should().Be(sidecarPath);
        sidecar.Language.Should().Be("fr");
        sidecar.IsForced.Should().BeTrue();
        sidecar.IsTextBased.Should().BeTrue();
        sidecar.Index.Should().BeGreaterThanOrEqualTo(SubtitleFileTrack.ExternalIndexBase);
    }

    [Test]
    public async Task Handle_ShouldNotDuplicateSidecarTracks_WhenTheFileIsProbedAgain()
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "Movie (2020).fr.srt"), "");

        await HandleAsync();
        await HandleAsync();

        (await _context.FileTracks.AsNoTracking().OfType<SubtitleFileTrack>().CountAsync()).Should().Be(2);
    }

    private async Task HandleAsync()
    {
        await _handler.Handle(
            new CreateFileMetadatasCommand { Id = _indexedFileId, FileType = FileType.Video },
            CancellationToken.None);
        _context.ChangeTracker.Clear();
    }

    private async Task<List<SubtitleFileTrack>> LoadSubtitleTracksAsync()
    {
        var metadataId = await _context.FileMetadatas
            .Where(m => m.IndexedFileId == _indexedFileId)
            .Select(m => m.Id)
            .SingleAsync();

        return await _context.FileTracks
            .AsNoTracking()
            .OfType<SubtitleFileTrack>()
            .Where(t => t.VideoFileMetadataId == metadataId)
            .ToListAsync();
    }
}
