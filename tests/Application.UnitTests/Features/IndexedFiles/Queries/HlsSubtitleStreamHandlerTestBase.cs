using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Queries;

/// <summary>
/// A video with one embedded text track (index <see cref="EmbeddedTrackIndex"/>) and one
/// subtitle file next to it (index <see cref="ExternalTrackIndex"/>).
/// </summary>
public abstract class HlsSubtitleStreamHandlerTestBase
{
    protected const int EmbeddedTrackIndex = 3;
    protected const int ExternalTrackIndex = SubtitleFileTrack.ExternalIndexBase + 12;

    protected const string Vtt =
        "WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nFirst\n\n00:00:40.000 --> 00:00:41.000\nSecond\n";

    private SqliteConnection _connection = null!;
    private string _folder = null!;

    protected ApplicationDbContext Context { get; private set; } = null!;
    protected IMediaAccessGuard AccessGuard { get; private set; } = null!;
    protected IMediaTranscoder Transcoder { get; private set; } = null!;
    protected IOptions<PathsConfiguration> Paths { get; private set; } = null!;
    protected string TranscodeDir { get; private set; } = null!;
    protected string MediaFilePath { get; private set; } = null!;
    protected string SidecarPath { get; private set; } = null!;
    protected Guid IndexedFileId { get; private set; }

    [SetUp]
    public async Task SetUpDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        Context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await Context.Database.EnsureCreatedAsync();

        _folder = Path.Combine(Path.GetTempPath(), "k7-hls-sub-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        MediaFilePath = Path.Combine(_folder, "Movie.mkv");
        await File.WriteAllBytesAsync(MediaFilePath, [0x00]);
        SidecarPath = Path.Combine(_folder, "Movie.fr.srt");
        await File.WriteAllTextAsync(SidecarPath, "1\n00:00:01,000 --> 00:00:02,000\nFirst\n");
        TranscodeDir = Path.Combine(_folder, "transcoding");
        Directory.CreateDirectory(TranscodeDir);
        Paths = Options.Create(new PathsConfiguration
        {
            Transcoding = TranscodeDir,
            Metadatas = Path.Combine(_folder, "metadatas")
        });

        IndexedFileId = Guid.NewGuid();
        var libraryId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        Context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        Context.Libraries.Add(new Library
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
        Context.IndexedFiles.Add(new IndexedFile
        {
            Id = IndexedFileId,
            LibraryId = libraryId,
            Name = "Movie",
            Extension = ".mkv",
            Path = MediaFilePath,
            Hash = 1,
            Size = 1,
            FileMetadata = new VideoFileMetadata
            {
                Id = Guid.NewGuid(),
                Container = "matroska",
                VideoBitrate = 5_000_000,
                VideoResolution = VideoResolutionIdentifier._1080p,
                Duration = TimeSpan.FromSeconds(90),
                SubtitleTracks =
                [
                    new SubtitleFileTrack { Index = EmbeddedTrackIndex, Codec = "subrip", Language = "en", IsTextBased = true },
                    new SubtitleFileTrack
                    {
                        Index = ExternalTrackIndex,
                        Source = SubtitleTrackSource.Sidecar,
                        ExternalPath = SidecarPath,
                        Codec = "subrip",
                        Language = "fr",
                        IsTextBased = true
                    }
                ]
            }
        });
        await Context.SaveChangesAsync();

        AccessGuard = Substitute.For<IMediaAccessGuard>();
        AccessGuard.EnsureAccessByIndexedFileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        Transcoder = Substitute.For<IMediaTranscoder>();
        Transcoder.ExtractSubtitleAsVttAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => File.WriteAllTextAsync(call.ArgAt<string>(2), Vtt));
    }

    [TearDown]
    public async Task TearDownDatabase()
    {
        Context.Dispose();
        await _connection.DisposeAsync();

        // A background extraction of the embedded track may still hold a file for an instant.
        for (var attempt = 0; attempt < 20 && Directory.Exists(_folder); attempt++)
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (IOException)
            {
                await Task.Delay(50);
            }
        }
    }

    protected static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(20);
    }
}
