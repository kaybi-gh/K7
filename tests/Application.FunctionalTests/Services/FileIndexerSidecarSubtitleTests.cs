using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Tests.Helpers.Fixtures;
using K7.Tests.Helpers.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Application.FunctionalTests.Services;

/// <summary>
/// A subtitle file added or removed next to a video leaves the video untouched: the scan has
/// to notice it without a new probe of that video.
/// </summary>
public class FileIndexerSidecarSubtitleTests : FileAndDatabaseFixture
{
    [Test]
    public async Task IndexAsync_ShouldFollowSubtitleFiles_WhenTheyChangeNextToAnUnchangedVideo()
    {
        var fileIndexer = Scope.ServiceProvider.GetRequiredService<IFileIndexer>();
        var library = await CreateMovieLibraryAsync();
        FileHelper.CreateTestFile("Inception (2010).mkv", "content");

        await fileIndexer.IndexAsync(library, CancellationToken.None);
        var metadataId = await AddProbedMetadataAsync();

        var subtitle = FileHelper.CreateTestFile("Inception (2010).fr.forced.srt", "1\n00:00:01,000 --> 00:00:02,000\nSalut\n");
        await fileIndexer.IndexAsync(library, CancellationToken.None);

        var tracks = await GetSubtitleTracksAsync(metadataId);
        tracks.Should().HaveCount(2);
        var sidecar = tracks.Should().ContainSingle(t => t.Source == SubtitleTrackSource.Sidecar).Subject;
        sidecar.ExternalPath.Should().Be(subtitle.FullName);
        sidecar.Language.Should().Be("fr");
        sidecar.IsForced.Should().BeTrue();
        sidecar.Index.Should().BeGreaterThanOrEqualTo(SubtitleFileTrack.ExternalIndexBase);

        FileHelper.DeleteTestFile("Inception (2010).fr.forced.srt");
        await fileIndexer.IndexAsync(library, CancellationToken.None);

        (await GetSubtitleTracksAsync(metadataId)).Should().ContainSingle()
            .Which.Source.Should().Be(SubtitleTrackSource.Embedded);
    }

    [Test]
    public async Task IndexAsync_ShouldFollowSubtitleFiles_WhenVideoAndSubtitleAreRenamedTogether()
    {
        var fileIndexer = Scope.ServiceProvider.GetRequiredService<IFileIndexer>();
        var library = await CreateMovieLibraryAsync();
        var video = FileHelper.CreateTestFile("Inception (2010).mkv", "content");
        var subtitle = FileHelper.CreateTestFile("Inception (2010).fr.srt", "1\n00:00:01,000 --> 00:00:02,000\nSalut\n");

        await fileIndexer.IndexAsync(library, CancellationToken.None);
        var metadataId = await AddProbedMetadataAsync();
        await fileIndexer.IndexAsync(library, CancellationToken.None);
        var before = (await GetSubtitleTracksAsync(metadataId)).Single(t => t.Source == SubtitleTrackSource.Sidecar);
        before.ExternalPath.Should().Be(subtitle.FullName);

        // Same content under a new name: the scan keeps the indexed file and does not probe it again.
        var renamedSubtitlePath = Path.Combine(FileHelper.TestDirectoryPath, "Inception 2010 Remux.fr.srt");
        File.Move(video.FullName, Path.Combine(FileHelper.TestDirectoryPath, "Inception 2010 Remux.mkv"));
        File.Move(subtitle.FullName, renamedSubtitlePath);
        await fileIndexer.IndexAsync(library, CancellationToken.None);

        var after = (await GetSubtitleTracksAsync(metadataId)).Should()
            .ContainSingle(t => t.Source == SubtitleTrackSource.Sidecar).Subject;
        after.ExternalPath.Should().Be(renamedSubtitlePath);
        // The track a user picked stays the same one.
        after.Index.Should().Be(before.Index);
    }

    /// <summary>The probe is a queued task: its result is stored here in its place.</summary>
    private static async Task<Guid> AddProbedMetadataAsync()
    {
        var context = Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var indexedFileId = await context.IndexedFiles.Select(f => f.Id).SingleAsync();
        var metadata = new VideoFileMetadata
        {
            Id = Guid.NewGuid(),
            IndexedFileId = indexedFileId,
            Container = "matroska",
            VideoBitrate = 5_000_000,
            VideoResolution = VideoResolutionIdentifier._1080p,
            Duration = TimeSpan.FromHours(2),
            SubtitleTracks =
            [
                new SubtitleFileTrack { Index = 2, Codec = "subrip", Language = "en", IsTextBased = true }
            ]
        };
        context.FileMetadatas.Add(metadata);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return metadata.Id;
    }

    private static async Task<List<SubtitleFileTrack>> GetSubtitleTracksAsync(Guid metadataId)
    {
        var context = Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.FileTracks
            .AsNoTracking()
            .OfType<SubtitleFileTrack>()
            .Where(t => t.VideoFileMetadataId == metadataId)
            .ToListAsync();
    }

    private static async Task<Library> CreateMovieLibraryAsync()
    {
        var group = new LibraryGroup
        {
            Id = Guid.NewGuid(),
            Title = "Movie Group",
            MediaType = LibraryMediaType.Movie
        };
        await AddAsync(group);

        var library = new Library
        {
            Id = Guid.NewGuid(),
            Title = "Movie Library",
            MediaType = LibraryMediaType.Movie,
            RootPath = FileHelper.TestDirectoryPath,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            LibraryGroupId = group.Id,
            RealtimeMonitorEnabled = false
        };
        await AddAsync(library);
        return library;
    }
}
