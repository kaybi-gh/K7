using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class MySpaceRequestsPageTests
{
    private const string Row = "[data-testid='my-request']";
    private const string Sheet = "[data-testid='my-request-sheet']";

    private IDiscoveryService _service = null!;
    private IK7Snackbar _snackbar = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService(issues: true);
        _snackbar = Substitute.For<IK7Snackbar>();
    }

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service, _snackbar);

    private static MediaIssueDto Issue(
        string title,
        MediaIssueStatus status = MediaIssueStatus.Open,
        DateTimeOffset? created = null,
        string category = MediaIssueCatalog.Categories.Audio,
        string problem = MediaIssueCatalog.Problems.AudioOutOfSync) => new()
        {
            Id = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            MediaType = MediaType.Movie,
            Title = title,
            Category = category,
            Problem = problem,
            Status = status,
            ReportedByUserId = Guid.NewGuid(),
            ReportedByName = "Camille",
            Created = created ?? DateTimeOffset.UtcNow
        };

    private static List<string> RowTitles(IRenderedComponent<MySpaceRequestsPage> cut) =>
        [.. cut.FindAll($"{Row} .k7-entity-row__title").Select(title => title.TextContent.Trim())];

    private static List<string> RowKinds(IRenderedComponent<MySpaceRequestsPage> cut) =>
        [.. cut.FindAll(Row).Select(row => row.GetAttribute("data-kind") ?? "")];

    private static void Pick(IRenderedComponent<MySpaceRequestsPage> cut, string select, string option) =>
        cut.FindAll($"[data-testid='{select}'] .k7-select-option")
            .Single(o => o.TextContent.Trim() == option)
            .Click();

    private void SetLists(
        IReadOnlyList<MediaRequestDto>? requests = null,
        IReadOnlyList<MediaIssueDto>? issues = null,
        IReadOnlyList<WatchlistItemDto>? wishes = null)
    {
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns(requests ?? []);
        _service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns(issues ?? []);
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns(wishes ?? []);
    }

    [Test]
    public void Render_ShouldSayTheServerFailed_WhenItCannotSayWhatIsOn()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='my-requests-load-failed']").Should().NotBeNull());
        cut.Markup.Should().NotContain("DisabledTitle");
    }

    [Test]
    public void Render_ShouldListRequestsProblemsAndWishes_NewestFirst()
    {
        var now = DateTimeOffset.UtcNow;
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending) with { Created = now.AddDays(-2), ReleaseYear = null }],
            issues: [Issue("Arrival", created: now.AddDays(-1))],
            wishes: [DiscoveryTestSetup.WatchlistItem("3", "Flow") with { AddedAt = now }]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Flow", "Arrival", "Sicario"));
        RowKinds(cut).Should().Equal("wish", "problem", "request");
        cut.FindAll($"{Row} .request-kind-chip").Select(chip => chip.TextContent.Trim())
            .Should().Equal("KindWish", "KindProblem", "KindRequest");
        cut.Markup.Should().Contain("StatusOpen").And.Contain("StatusPending");
    }

    [Test]
    public void KindFilter_ShouldKeepOnlyTheProblems_AndOfferOnlyTheirStates()
    {
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)],
            issues: [Issue("Arrival")],
            wishes: [DiscoveryTestSetup.WatchlistItem("3", "Flow")]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceRequestsPage>();
        cut.WaitForAssertion(() => RowTitles(cut).Should().HaveCount(3));

        Pick(cut, "my-requests-filter-kind", "KindProblem");

        cut.WaitForAssertion(() => RowKinds(cut).Should().Equal("problem"));
        cut.FindAll("[data-testid='my-requests-filter-status'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("AllStatuses", "StatusOpen", "StatusResolved", "StatusDismissed");
    }

    [Test]
    public void Render_ShouldOpenOnTheWishes_WhenTheAddressNamesThem()
    {
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)],
            wishes: [DiscoveryTestSetup.WatchlistItem("3", "Flow")]);
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/my-space/requests?kind=wish");

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowKinds(cut).Should().Equal("wish"));
    }

    [Test]
    public void Render_ShouldLeadTheFormerAddressOfTheWatchlistToTheWishes()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/my-space/watchlist");

        ctx.Render<MySpaceRequestsPage>();

        navigation.Uri.Should().EndWith("/my-space/requests?kind=wish");
        _service.DidNotReceive().GetMyMediaRequestsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void ProblemSheet_ShouldShowWhatWasReported_AndCancelItWhileOpen()
    {
        var issue = Issue("Arrival") with { TrackLabel = "English - AC3 5.1", Comment = "Two seconds late" };
        SetLists(issues: [issue]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"issue-{issue.Id:N}"));

        cut.WaitForAssertion(() => cut.Find(Sheet).Should().NotBeNull());
        cut.Find("[data-testid='media-issue-problem']").TextContent.Should().Contain("CategoryAudio").And.Contain("ProblemAudioOutOfSync");
        cut.Find("[data-testid='media-issue-track']").TextContent.Should().Contain("English - AC3 5.1");
        cut.Find("[data-testid='media-issue-comment']").TextContent.Should().Be("Two seconds late");
        cut.FindAll("[data-testid='media-issue-reporter']").Should().BeEmpty("the reporter knows who they are");

        cut.Find(".my-request-cancel-issue").Click();

        cut.WaitForAssertion(() => _service.Received(1).CancelMediaIssueAsync(issue.Id, Arg.Any<CancellationToken>()));
        _snackbar.Received(1).Add("IssueCanceled", K7Severity.Success, Arg.Any<string?>());
    }

    [Test]
    public void ProblemSheet_ShouldGiveTheAnswer_AndOfferNoCancel_OnceClosed()
    {
        var issue = Issue("Arrival", MediaIssueStatus.Resolved) with
        {
            ResolutionNote = "File replaced",
            ResolvedByName = "Admin",
            ResolvedAt = DateTimeOffset.UtcNow
        };
        SetLists(issues: [issue]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"issue-{issue.Id:N}"));

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-issue-note']").TextContent.Should().Be("File replaced"));
        cut.FindAll(".my-request-cancel-issue").Should().BeEmpty();
    }

    [Test]
    public void RequestSheet_ShouldCancelOnlyAPendingRequest()
    {
        var pending = DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending);
        var approved = DiscoveryTestSetup.Request("3", "Flow", MediaRequestStatus.Approved);
        SetLists(requests: [pending, approved]);
        using var ctx = CreateContext();

        var other = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"request-{approved.Id:N}"));
        other.WaitForAssertion(() => other.Find(Sheet).Should().NotBeNull());
        other.FindAll(".my-request-cancel").Should().BeEmpty("only a pending request can be cancelled by its author");

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"request-{pending.Id:N}"));
        cut.WaitForAssertion(() => cut.Find(".my-request-cancel").Should().NotBeNull());
        cut.Find(".my-request-cancel").Click();

        cut.WaitForAssertion(() => _service.Received(1).DeleteMediaRequestAsync(pending.Id, Arg.Any<CancellationToken>()));
    }

    [Test]
    public void WishSheet_ShouldRemoveTheTitleFromTheWatchlist()
    {
        var wish = DiscoveryTestSetup.WatchlistItem("9", "Severance", MediaType.Serie);
        SetLists(wishes: [wish]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"wish-{wish.Id:N}"));
        cut.WaitForAssertion(() => cut.Find(".my-request-remove-wish").Should().NotBeNull());

        cut.Find(".my-request-remove-wish").Click();

        cut.WaitForAssertion(() => _service.Received(1).RemoveFromWatchlistAsync(MediaType.Serie, "9", Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Action_ShouldSaySo_WhenTheServerRefuses()
    {
        var wish = DiscoveryTestSetup.WatchlistItem("1", "Arrival");
        SetLists(wishes: [wish]);
        _service.RemoveFromWatchlistAsync(MediaType.Movie, "1", Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException()));
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"wish-{wish.Id:N}"));
        cut.WaitForAssertion(() => cut.Find(".my-request-remove-wish").Should().NotBeNull());

        cut.Find(".my-request-remove-wish").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("ActionFailed", K7Severity.Error, Arg.Any<string?>()));
        RowTitles(cut).Should().Equal("Arrival");
    }

    [Test]
    public void Render_ShouldNotReadTheWatchlist_WhenItIsTurnedOff()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => _service.Received(1).GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()));
        _service.Received(1).GetMyMediaRequestsAsync(Arg.Any<CancellationToken>());
        _service.DidNotReceive().GetMyWatchlistAsync(Arg.Any<CancellationToken>());
        cut.Find("[data-testid='my-requests-empty']").Should().NotBeNull();
    }

    [Test]
    public void Render_ShouldSayEverythingIsOff_OnlyWhenNothingIsEnabledAndNothingIsListed()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false, requests: false, issues: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='my-requests-disabled']").Should().NotBeNull());

        // A problem reported while the reports were on stays listed.
        _service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaIssueDto>)[Issue("Arrival")]);
        using var other = CreateContext();
        var listed = other.Render<MySpaceRequestsPage>();
        listed.WaitForAssertion(() => RowTitles(listed).Should().Equal("Arrival"));
    }

    [Test]
    public void Render_ShouldLinkToDiscover_OnlyWhenTheAccountMayUseIt()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceRequestsPage>();
        cut.WaitForAssertion(() => cut.Find("a[href='/discover']").TextContent.Should().Contain("Discover"));

        _service = DiscoveryTestSetup.CreateService(discover: false);
        using var other = CreateContext();
        var off = other.Render<MySpaceRequestsPage>();

        off.WaitForAssertion(() => off.Find("[data-testid='my-requests-empty']").Should().NotBeNull());
        off.FindAll("a[href='/discover']").Should().BeEmpty();
    }
}
