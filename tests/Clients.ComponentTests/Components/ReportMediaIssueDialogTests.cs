using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ReportMediaIssueDialogTests
{
    private const string Submit = "[data-testid='report-media-issue-submit']";

    private readonly Guid _mediaId = Guid.NewGuid();
    private IDiscoveryService _discovery = null!;
    private IMediaService _medias = null!;
    private IClientDiagnosticReportBuilder _reports = null!;
    private IK7DialogInstance _dialog = null!;

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.CreateMediaIssueAsync(Arg.Any<CreateMediaIssueRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new MediaIssueResult(Saved(call.Arg<CreateMediaIssueRequest>()), null));
        ctx.Services.AddSingleton(_discovery);

        _medias = Substitute.For<IMediaService>();
        ctx.Services.AddSingleton(_medias);

        _reports = Substitute.For<IClientDiagnosticReportBuilder>();
        _reports.StoreAsync(Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        ctx.Services.AddSingleton(_reports);

        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        _dialog = Substitute.For<IK7DialogInstance>();
        return ctx;
    }

    private MediaIssueDto Saved(CreateMediaIssueRequest request) => new()
    {
        Id = Guid.NewGuid(),
        MediaId = _mediaId,
        MediaType = MediaType.Movie,
        Title = "Dune",
        Category = request.Category,
        Problem = request.Problem,
        Status = MediaIssueStatus.Open,
        ReportedByUserId = Guid.NewGuid(),
        Created = DateTimeOffset.UtcNow
    };

    private IRenderedComponent<ReportMediaIssueDialog> Render(BunitContext ctx, MediaType mediaType) =>
        ctx.Render<ReportMediaIssueDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaId, _mediaId)
            .Add(d => d.MediaType, mediaType));

    private static List<string> Options(IRenderedComponent<ReportMediaIssueDialog> cut, string step) =>
        [.. cut.FindAll($"[data-testid='{step}'] .k7-option-list__item").Select(o => o.TextContent.Trim())];

    private static void Choose(IRenderedComponent<ReportMediaIssueDialog> cut, string step, string option) =>
        cut.FindAll($"[data-testid='{step}'] .k7-option-list__item").Single(o => o.TextContent.Trim() == option).Click();

    private void GiveTracks()
    {
        var file = new IndexedFileDto
        {
            Id = Guid.NewGuid(),
            LibraryId = Guid.NewGuid(),
            Name = "dune",
            Extension = ".mkv",
            Path = "dune.mkv",
            Hash = 1,
            Size = 1,
            FileMetadata = new VideoFileMetadataDto
            {
                Container = "mkv",
                VideoBitrate = 1,
                VideoResolution = VideoResolutionIdentifier._1080p,
                AudioTracks =
                [
                    new AudioFileTrackDto { Index = 1, Language = "eng", Codec = "AC3", Channels = 6 },
                    new AudioFileTrackDto { Index = 2, Language = "fre", Codec = "AAC", Channels = 2 }
                ],
                SubtitleTracks = [new SubtitleFileTrackDto { Index = 3, Language = "fre", Codec = "srt" }]
            }
        };
        _medias.GetMediaAsync(_mediaId, Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(new MovieDto { Id = _mediaId, Title = "Dune", IndexedFiles = [file] });
    }

    [Test]
    public void Render_ShouldOfferTheCategoriesOfAMovie()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, MediaType.Movie);

        Options(cut, "report-media-issue-categories")
            .Should().Equal("CategoryVideo", "CategoryAudio", "CategorySubtitles", "CategoryMetadata", "CategoryOther");
        cut.FindAll("[data-testid='report-media-issue-problems']").Should().BeEmpty("the problems follow the category");
        cut.Find(Submit).HasAttribute("disabled").Should().BeTrue();
    }

    [TestCase(MediaType.MusicArtist, new[] { "CategoryMetadata", "CategoryOther" })]
    [TestCase(MediaType.MusicAlbum, new[] { "CategoryAudio", "CategoryMetadata", "CategoryOther" })]
    [TestCase(MediaType.Serie, new[] { "CategoryMetadata", "CategoryOther" })]
    public void Render_ShouldOfferOnlyTheCategoriesThatFitTheMedia(MediaType mediaType, string[] expected)
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, mediaType);

        Options(cut, "report-media-issue-categories").Should().Equal(expected);
    }

    [Test]
    public void ChoosingACategory_ShouldOfferItsProblems()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, MediaType.MusicTrack);

        Choose(cut, "report-media-issue-categories", "CategoryAudio");

        Options(cut, "report-media-issue-problems")
            .Should().Equal("ProblemAudioWrongTrack", "ProblemAudioNoSound", "ProblemAudioDamaged");
    }

    [Test]
    public void TrackPicker_ShouldShowOnlyForTheSoundOrTheSubtitlesOfAVideo()
    {
        using var ctx = CreateContext();
        GiveTracks();
        var cut = Render(ctx, MediaType.Movie);

        Choose(cut, "report-media-issue-categories", "CategoryAudio");
        cut.FindAll("[data-testid='report-media-issue-track'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().HaveCount(3).And.Contain("TrackUnknown");

        Choose(cut, "report-media-issue-categories", "CategorySubtitles");
        cut.FindAll("[data-testid='report-media-issue-track'] .k7-select-option").Should().HaveCount(2);

        Choose(cut, "report-media-issue-categories", "CategoryMetadata");
        cut.FindAll("[data-testid='report-media-issue-track']").Should().BeEmpty();
    }

    [Test]
    public void TrackPicker_ShouldNotShow_ForTheSoundOfAnAlbum()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, MediaType.MusicAlbum);

        Choose(cut, "report-media-issue-categories", "CategoryAudio");

        cut.FindAll("[data-testid='report-media-issue-track']").Should().BeEmpty();
        _medias.DidNotReceive().GetMediaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>(), Arg.Any<bool>());
    }

    [Test]
    public void SomethingElse_ShouldRequireAComment()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryOther");

        Choose(cut, "report-media-issue-problems", "ProblemOtherSomethingElse");

        cut.Find(Submit).HasAttribute("disabled").Should().BeTrue("the problem says nothing by itself");
        cut.Find("[data-testid='report-media-issue-comment']").TextContent.Should().Contain("CommentRequired");

        cut.Find("[data-testid='report-media-issue-comment'] textarea").Input("The cover is upside down");

        cut.Find(Submit).HasAttribute("disabled").Should().BeFalse();
    }

    [Test]
    public void SendReport_ShouldBeCheckedByDefault_AndLinkTheReport()
    {
        var reportId = Guid.NewGuid();
        using var ctx = CreateContext();
        _reports.StoreAsync(Arg.Any<CancellationToken>()).Returns(reportId);
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryVideo");
        Choose(cut, "report-media-issue-problems", "ProblemVideoStutter");

        cut.Find("[data-testid='report-media-issue-send-report'] input[type='checkbox']").HasAttribute("checked").Should().BeTrue();
        cut.Find(Submit).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).CreateMediaIssueAsync(
            Arg.Is<CreateMediaIssueRequest>(r =>
                r.MediaId == _mediaId
                && r.Category == MediaIssueCatalog.Categories.Video
                && r.Problem == MediaIssueCatalog.Problems.Stutter
                && r.ClientReportId == reportId
                && r.TrackIndex == null),
            Arg.Any<CancellationToken>()));
        _dialog.Received(1).Close(Arg.Is<K7DialogResult>(r => r.Data is MediaIssueDto));
    }

    [Test]
    public void SendReport_ShouldSendNothing_WhenUnchecked()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryVideo");
        Choose(cut, "report-media-issue-problems", "ProblemVideoStutter");

        cut.Find("[data-testid='report-media-issue-send-report'] .k7-checkbox-list__row").Click();
        cut.Find(Submit).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).CreateMediaIssueAsync(
            Arg.Is<CreateMediaIssueRequest>(r => r.ClientReportId == null), Arg.Any<CancellationToken>()));
        _reports.DidNotReceive().StoreAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void SendReport_ShouldStillSendTheProblem_WhenTheReportFails()
    {
        using var ctx = CreateContext();
        _reports.StoreAsync(Arg.Any<CancellationToken>()).Returns<Guid>(_ => throw new HttpRequestException("down"));
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryVideo");
        Choose(cut, "report-media-issue-problems", "ProblemVideoStutter");

        cut.Find(Submit).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).CreateMediaIssueAsync(
            Arg.Is<CreateMediaIssueRequest>(r => r.ClientReportId == null), Arg.Any<CancellationToken>()));
        _dialog.Received(1).Close(Arg.Any<K7DialogResult>());
    }

    [Test]
    public void Submit_ShouldSendTheTrackPicked()
    {
        using var ctx = CreateContext();
        GiveTracks();
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryAudio");
        Choose(cut, "report-media-issue-problems", "ProblemAudioOutOfSync");

        cut.FindAll("[data-testid='report-media-issue-track'] .k7-select-option")
            .First(o => o.TextContent.Trim() != "TrackUnknown")
            .Click();
        cut.Find(Submit).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).CreateMediaIssueAsync(
            Arg.Is<CreateMediaIssueRequest>(r => r.TrackIndex == 1 && !string.IsNullOrEmpty(r.TrackLabel)),
            Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Submit_ShouldSayTheProblemIsAlreadyReported_AndStayOpen()
    {
        using var ctx = CreateContext();
        _discovery.CreateMediaIssueAsync(Arg.Any<CreateMediaIssueRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MediaIssueResult(null, MediaIssueErrorCodes.AlreadyReported));
        var cut = Render(ctx, MediaType.Movie);
        Choose(cut, "report-media-issue-categories", "CategoryVideo");
        Choose(cut, "report-media-issue-problems", "ProblemVideoStutter");

        cut.Find(Submit).Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid='report-media-issue-error']").TextContent.Should().Contain("AlreadyReported"));
        _dialog.DidNotReceive().Close(Arg.Any<K7DialogResult>());
    }
}
