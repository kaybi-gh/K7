using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminDiagnosticsPagesTests
{
    private static readonly Guid LibraryId = Guid.NewGuid();

    private IDiagnosticsService _api = null!;
    private ILibraryService _libraries = null!;

    [Test]
    public void Dashboard_ShouldSetApartWhatNeedsAPerson()
    {
        using var ctx = CreateContext(orphanFiles: 4, missingPictures: 9);

        var cut = ctx.Render<AdminDiagnosticsPanel>();

        cut.Find("[data-testid=diagnostics-needs-you]").QuerySelectorAll(".diagnostics__issue").Should().ContainSingle()
            .Which.GetAttribute("data-testid").Should().Be("diagnostics-OrphanFile");
        cut.Find("[data-testid=diagnostics-alone]").QuerySelectorAll(".diagnostics__issue").Should().ContainSingle()
            .Which.QuerySelector("a")!.GetAttribute("href").Should().Be("/admin/diagnostics/details?issue=MissingPictures");
    }

    [Test]
    public void Dashboard_ShouldLeaveTheBarOut_WhenTheServerDoesNotKnowTheState()
    {
        using var ctx = CreateContext(orphanFiles: 4);

        var cut = ctx.Render<AdminDiagnosticsPanel>();

        cut.FindAll(".diagnostics__bar").Should().BeEmpty();
        cut.FindAll(".diagnostics__issue").Should().ContainSingle();
    }

    [Test]
    public void Dashboard_ShouldDrawOnlyThePartsThatHaveSomething()
    {
        using var ctx = CreateContext(orphanFiles: 4);
        _api.GetDiagnosticsStateAsync(default, default).ReturnsForAnyArgs(
            new DiagnosticsStateDto { HealthyCount = 10, ToCompleteCount = 0, ToCheckCount = 4, BlockedCount = 0 });

        var cut = ctx.Render<AdminDiagnosticsPanel>();

        cut.FindAll(".diagnostics__bar > span").Should().HaveCount(2);
    }

    [Test]
    public void Dashboard_ShouldScanTheLibraryAgain_WhenAFolderIsRetried()
    {
        using var ctx = CreateContext(inaccessiblePaths: 1);
        var cut = ctx.Render<AdminDiagnosticsPanel>();

        cut.Find("[data-testid=diagnostics-InaccessiblePath] button").Click();

        _libraries.Received(1).IndexLibraryFilesAsync(LibraryId, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Details_ShouldOpenTheIssueOfTheLink()
    {
        using var ctx = CreateContext(orphanFiles: 4, missingPictures: 9);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/diagnostics/details?issue=MissingPictures");

        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();

        cut.Find(".diagnostics-details__title").TextContent.Should().Be("MissingPictures");
        cut.FindAll(".diagnostics-details__nav-item").Should().HaveCount(2);
        cut.Find("[aria-current=true]").TextContent.Should().Contain("MissingPictures");
    }

    [Test]
    public void Details_ShouldOpenTheFirstIssueOfTheSeverity_WhenAnOlderLinkAsksForOne()
    {
        using var ctx = CreateContext(orphanFiles: 4, missingChapters: 9);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/diagnostics/details?severity=info");

        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();

        cut.Find(".diagnostics-details__title").TextContent.Should().Be("MissingChapters");
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("details?issue=MissingChapters");
    }

    [Test]
    public void Details_ShouldPutTheChosenIssueInTheUrl()
    {
        using var ctx = CreateContext(orphanFiles: 4, missingPictures: 9);
        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();
        cut.Find(".diagnostics-details__title").TextContent.Should().Be("OrphanFiles");

        cut.InvokeAsync(() => cut.FindAll(".diagnostics-details__nav-item")[1].Click());

        cut.WaitForAssertion(() => cut.Find(".diagnostics-details__title").TextContent.Should().Be("MissingPictures"));
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("issue=MissingPictures");
    }

    [Test]
    public void Decide_ShouldKeepTheChosenEntryAndShowTheNextGroup()
    {
        using var ctx = CreateContext();
        var (first, second) = (Entry("First"), Entry("Second"));
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 2,
            Groups = [new() { CanMerge = true, Entries = [first, second] }, new() { CanMerge = true, Entries = [Entry("Third"), Entry("Fourth")] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDecidePanel>();

        cut.FindAll(".diagnostics-decide__entry")[1].QuerySelector("button")!.Click();

        _api.Received(1).FixDiagnosticItemsAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { first.Id, second.Id })),
            DiagnosticFixAction.MergeDuplicateExternalIds,
            second.Id,
            Arg.Any<CancellationToken>());
        cut.Find(".diagnostics-decide__name").TextContent.Should().Be("Third");
    }

    [Test]
    public void Decide_ShouldChangeNothing_WhenLeftForLater()
    {
        using var ctx = CreateContext();
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 1,
            Groups = [new() { CanMerge = true, Entries = [Entry("First"), Entry("Second")] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDecidePanel>();

        cut.Find(".diagnostics-decide__later button").Click();

        _api.DidNotReceiveWithAnyArgs().FixDiagnosticItemsAsync(default!, default, default, default);
        cut.FindAll(".diagnostics-decide__entry").Should().BeEmpty();
        cut.Markup.Should().Contain("DecideDone");
    }

    [Test]
    public void Decide_ShouldOfferToIdentifyAgain_WhenTheEntriesCannotBeMerged()
    {
        using var ctx = CreateContext();
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 1,
            Groups = [new() { CanMerge = false, Entries = [Entry("Movie"), Entry("Other") with { MediaType = MediaType.SerieEpisode }] }]
        });

        var cut = ctx.Render<AdminDiagnosticsDecidePanel>();

        cut.Markup.Should().NotContain("KeepThis");
        cut.FindAll(".diagnostics-decide__entry button").Should().ContainSingle().Which.TextContent.Trim().Should().Be("ReIdentifyThis");
    }

    [Test]
    public void Decide_ShouldComeBackToTheSameChoice_WhenASheetWasOpened()
    {
        using var ctx = CreateContext();
        var third = Entry("Third");
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 2,
            Groups = [new() { CanMerge = true, Entries = [Entry("First"), Entry("Second")] }, new() { CanMerge = true, Entries = [third, Entry("Fourth")] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDecidePanel>();
        cut.Find(".diagnostics-decide__later button").Click();
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain($"at={third.Id}");

        // The page is built again on the address it was left with.
        var back = ctx.Render<AdminDiagnosticsDecidePanel>();

        back.Find(".diagnostics-decide__name").TextContent.Should().Be("Third");
    }

    [Test]
    public void Details_ShouldShowTheCopiesTogether_WhenTheyAreDuplicates()
    {
        using var ctx = CreateContext(duplicates: 2);
        var (first, second) = (Entry("First"), Entry("Second"));
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 1,
            Groups = [new() { CanMerge = true, Entries = [first, second] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();
        var group = cut.Find(".duplicate-group");
        group.QuerySelectorAll(".duplicate-group__entry").Should().HaveCount(2);
        group.QuerySelectorAll(".duplicate-group__fullest").Should().ContainSingle();

        group.QuerySelectorAll("button")[1].Click();

        _api.Received(1).FixDiagnosticItemsAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { first.Id, second.Id })),
            DiagnosticFixAction.MergeDuplicateExternalIds,
            second.Id,
            Arg.Any<CancellationToken>());
        cut.FindAll(".duplicate-group").Should().BeEmpty();
    }

    [Test]
    public void Dashboard_ShouldListTheLibraries_WhenThereAreSeveral()
    {
        using var ctx = CreateContext(orphanFiles: 4, otherLibrary: true);

        var cut = ctx.Render<AdminDiagnosticsPanel>();

        var lines = cut.Find("[data-testid=diagnostics-libraries]").QuerySelectorAll(".diagnostics__issue");
        lines.Should().HaveCount(2);
        lines[0].QuerySelector("a")!.GetAttribute("href").Should().Be($"/admin/diagnostics/details?libraryId={LibraryId}");
        lines[1].QuerySelector("a").Should().BeNull("nothing waits in it");
    }

    [Test]
    public void Dashboard_ShouldLeadToTheIgnoredLines_WhenThereAreSome()
    {
        using var ctx = CreateContext(orphanFiles: 4);
        _api.GetDiagnosticsStateAsync(default, default).ReturnsForAnyArgs(
            new DiagnosticsStateDto { HealthyCount = 1, ToCompleteCount = 0, ToCheckCount = 0, BlockedCount = 0, IgnoredCount = 3 });

        var cut = ctx.Render<AdminDiagnosticsPanel>();

        var line = cut.Find("[data-testid=diagnostics-ignored]");
        line.QuerySelector("a")!.GetAttribute("href").Should().Be("/admin/diagnostics/details?ignored=true");
        line.QuerySelector(".diagnostics__issue-count")!.TextContent.Should().Be("3");
    }

    [Test]
    public void Details_ShouldOpenTheIgnoredLines_AndLeaveThemForAnIssue()
    {
        using var ctx = CreateContext(orphanFiles: 4);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/admin/diagnostics/details?ignored=true");

        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();

        cut.Find(".diagnostics-details__title").TextContent.Should().Be("Ignored");
        cut.Find("[aria-current=true]").GetAttribute("data-testid").Should().Be("diagnostics-ignored");
        cut.FindAll(".diagnostics-details__issue-actions").Should().BeEmpty();

        cut.InvokeAsync(() => cut.Find(".diagnostics-details__nav-item").Click());

        cut.Find(".diagnostics-details__title").TextContent.Should().Be("OrphanFiles");
        navigation.Uri.Should().EndWith("details?issue=OrphanFile");
    }

    [Test]
    public void Details_ShouldKeepBoth_WhenAFilmIsAlsoAnEpisode()
    {
        using var ctx = CreateContext(duplicates: 2);
        var (film, episode) = (Entry("Film"), Entry("Episode") with { MediaType = MediaType.SerieEpisode });
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 1,
            Groups = [new() { CanMerge = false, Entries = [film, episode] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDetailsPanel>();
        cut.Find(".duplicate-group__note").TextContent.Should().Be("FilmAndEpisodeHint");

        cut.Find(".duplicate-group__ignore button").Click();

        _api.Received(1).IgnoreDiagnosticItemsAsync(
            Arg.Is<IgnoreDiagnosticItemsRequest>(r => r.Ignored
                && r.Issue == DiagnosticIssue.DuplicateExternalId
                && r.EntityIds!.SequenceEqual(new[] { film.Id, episode.Id })),
            Arg.Any<CancellationToken>());
        cut.FindAll(".duplicate-group").Should().BeEmpty();
    }

    [Test]
    public void Decide_ShouldIgnoreTheWholeGroup_AndBringTheNextOne()
    {
        using var ctx = CreateContext(duplicates: 4);
        var (first, second) = (Entry("First"), Entry("Second"));
        _api.GetDuplicateGroupsAsync(default, default).ReturnsForAnyArgs(new DuplicateGroupsDto
        {
            TotalCount = 2,
            Groups = [new() { CanMerge = true, Entries = [first, second] }, new() { CanMerge = true, Entries = [Entry("Third"), Entry("Fourth")] }]
        });
        var cut = ctx.Render<AdminDiagnosticsDecidePanel>();

        cut.FindAll(".diagnostics-decide__later button")[1].Click();

        _api.Received(1).IgnoreDiagnosticItemsAsync(
            Arg.Is<IgnoreDiagnosticItemsRequest>(r => r.Ignored && r.EntityIds!.SequenceEqual(new[] { first.Id, second.Id })),
            Arg.Any<CancellationToken>());
        cut.Find(".diagnostics-decide__name").TextContent.Should().Be("Third");
    }

    private static DuplicateEntryDto Entry(string name) =>
        new() { Id = Guid.NewGuid(), Name = name, MediaType = MediaType.Movie, LibraryId = LibraryId };

    private BunitContext CreateContext(int orphanFiles = 0, int missingPictures = 0, int missingChapters = 0, int inaccessiblePaths = 0, int duplicates = 0, bool otherLibrary = false)
    {
        var ctx = new BunitContext();
        _api = Substitute.For<IDiagnosticsService>();
        _api.GetDiagnosticsStateAsync(default, default).ReturnsForAnyArgs((DiagnosticsStateDto?)null);
        var library = new LibraryHealthSummaryDto
        {
            LibraryId = LibraryId,
            LibraryTitle = "Films",
            MediaType = LibraryMediaType.Movie,
            TotalMediaCount = 0,
            MediaMissingPicturesCount = missingPictures,
            MediaMissingExternalIdCount = 0,
            MediaMissingMetadataCount = 0,
            MediaWithoutFilesCount = 0,
            StaleMetadataCount = 0,
            MissingMembersCount = 0,
            TotalIndexedFileCount = 0,
            OrphanIndexedFileCount = orphanFiles,
            IdentifiedOrphanIndexedFileCount = 0,
            UnidentifiedIndexedFileCount = 0,
            MissingFileMetadataCount = 0,
            MissingHlsSegmentsCount = 0,
            MissingChaptersCount = missingChapters,
            MissingThemeSongCount = 0,
            MissingIntroOutroCount = 0,
            MissingAudioAnalysisCount = 0,
            DuplicateExternalIdCount = duplicates,
            SuspectedDuplicateMediaCount = 0,
            MusicIdentificationReviewCount = 0,
            InaccessiblePathCount = inaccessiblePaths,
            PendingBackgroundTaskCount = 0,
            FailedBackgroundTaskCount = 0
        };
        var empty = library with { LibraryId = Guid.NewGuid(), LibraryTitle = "Empty", OrphanIndexedFileCount = 0 };
        _api.GetDiagnosticsSummaryAsync(default).ReturnsForAnyArgs(otherLibrary ? [library, empty] : [library]);
        _libraries = Substitute.For<ILibraryService>();
        ctx.Services.AddSingleton(_api);
        ctx.Services.AddSingleton(_libraries);
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IPageFilterStorage>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminDiagnosticsPanel>(ctx);
        AddLocalizer<MusicIdentificationReviewDialog>(ctx);
        AddLocalizer<MediaCardContextMenu>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
    }
}
