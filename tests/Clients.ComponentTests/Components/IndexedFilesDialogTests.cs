using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class IndexedFilesDialogTests
{
    [Test]
    public void Render_ShouldNameTheVersionAndItsTracks_WhenTheFileIsAnalyzed()
    {
        // Arrange
        using var ctx = CreateContext();
        var file = CreateFile(new VideoFileMetadataDto
        {
            Container = "matroska",
            VideoBitrate = 0,
            VideoResolution = VideoResolutionIdentifier._1080p,
            Duration = TimeSpan.FromSeconds(8000),
            VideoTracks = [new VideoFileTrackDto { Width = 1920, Height = 1080, Codec = "hevc", Profile = "Main", Level = 120 }],
            AudioTracks = [new AudioFileTrackDto { Language = "und", Name = "und", Codec = "eac3", Channels = 6, ChannelLayout = "5.1(side)", SampleRateHz = 48000, IsDefault = true }],
            SubtitleTracks = [new SubtitleFileTrackDto { Codec = "subrip", IsForced = true }]
        });

        // Act
        var cut = Render(ctx, file);

        // Assert
        cut.Find(".indexed-file__title").TextContent.Should().Be("1080p HEVC");
        cut.Find(".indexed-file__facts").TextContent.Should().Contain("MKV").And.Contain("5 Mbps");
        cut.FindAll(".indexed-file-tracks__detail").Select(x => x.TextContent)
            .Should().Equal("HEVC Main 4.0", "EAC3, 5.1, 48 kHz", "SRT");
        cut.FindAll(".indexed-file-tracks__name")[1].TextContent.Should().NotContain("und,").And.NotEndWith(", und");
        cut.FindAll(".indexed-file-tracks__use")[1].TextContent.Should().NotBeEmpty();
    }

    [Test]
    public void Render_ShouldFallBackToTheFileName_WhenTheFileIsNotAnalyzed()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, CreateFile(null));

        cut.Find(".indexed-file__title").TextContent.Should().Be("Alien");
        cut.Find(".indexed-file__origin").TextContent.Should().Contain("/movies/Alien.mkv");
        cut.FindAll(".indexed-file-tracks").Should().BeEmpty();
    }

    [TestCase(1, 0, 0)]
    [TestCase(3, 3, 0)]
    [TestCase(4, 0, 1)]
    public void Render_ShouldShowOneFileAndAWayToPick_WhenThereAreSeveral(int count, int expectedTabs, int expectedSelects)
    {
        using var ctx = CreateContext();
        var files = Enumerable.Range(1, count).Select(i => CreateFile(null, size: i * 1_000_000_000L)).ToArray();

        var cut = Render(ctx, files);

        cut.FindAll(".indexed-file").Should().ContainSingle();
        cut.FindAll("[role=tab]").Should().HaveCount(expectedTabs);
        cut.FindAll(".indexed-files-picker .k7-select-wrap").Should().HaveCount(expectedSelects);
    }

    [Test]
    public void Tab_ShouldShowItsFile_AndNameTheSizeWhenTitlesAreTheSame()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, CreateFile(null, "/a.mkv", 5_000_000_000), CreateFile(null, "/b.mkv", 9_000_000_000));

        cut.FindAll("[role=tab]")[1].Click();

        cut.Find(".indexed-file__origin").TextContent.Should().Contain("/b.mkv");
        cut.FindAll("[role=tab]").Select(t => t.TextContent.Trim()).Should().OnlyHaveUniqueItems();
    }

    private static IndexedFileDto CreateFile(VideoFileMetadataDto? metadata, string path = "/movies/Alien.mkv", long size = 5_000_000_000) => new()
    {
        Id = Guid.NewGuid(),
        LibraryId = Guid.NewGuid(),
        Name = "Alien",
        Extension = ".mkv",
        Path = path,
        Hash = 1,
        Size = size,
        FileMetadata = metadata
    };

    private static IRenderedComponent<IndexedFilesDialog> Render(BunitContext ctx, params IndexedFileDto[] files) =>
        ctx.Render<IndexedFilesDialog>(p => p
            .AddCascadingValue(Substitute.For<IK7DialogInstance>())
            .Add(d => d.Media, new MovieDto { IndexedFiles = files }));

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IFederationService>());
        return ctx;
    }
}
