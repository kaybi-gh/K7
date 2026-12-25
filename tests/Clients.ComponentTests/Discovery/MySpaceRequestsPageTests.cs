using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Constants;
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

    private static void Pick(IRenderedComponent<MySpaceRequestsPage> cut, string select, string option)
    {
        OpenFilters(cut);
        cut.FindAll($"[data-testid='{select}'] .k7-select-option")
            .Single(o => o.TextContent.Trim() == option)
            .Click();
    }

    private static void OpenFilters(IRenderedComponent<MySpaceRequestsPage> cut)
    {
        if (cut.FindAll("[data-testid='my-requests-filters']").Count == 0)
            cut.Find("[data-testid='my-requests-filters-toggle']").Click();
    }

    private void SetLists(
        IReadOnlyList<MediaRequestDto>? requests = null,
        IReadOnlyList<MediaIssueDto>? issues = null)
    {
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns(requests ?? []);
        _service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns(issues ?? []);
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
    public void Render_ShouldListRequestsAndProblems_NewestFirst_WithoutTheWishes()
    {
        var now = DateTimeOffset.UtcNow;
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending) with { Created = now.AddDays(-2), ReleaseYear = null }],
            issues: [Issue("Arrival", created: now.AddDays(-1))]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Arrival", "Sicario"));
        RowKinds(cut).Should().Equal("problem", "request");
        cut.FindAll($"{Row} .request-kind-chip").Select(chip => chip.TextContent.Trim())
            .Should().Equal("KindProblem", "KindRequest");
        OpenFilters(cut);
        cut.FindAll("[data-testid='my-requests-filter-kind'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Contain("KindProblem").And.NotContain("KindWish", "wishes live in the wish collections");
        cut.Markup.Should().Contain("StatusOpen").And.Contain("StatusPending");
    }

    [Test]
    public void Render_ShouldOpenOnTheFiltersLastLeftOnTheDevice()
    {
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)],
            issues: [Issue("Arrival")]);
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IPageFilterStorage>()
            .LoadAsync<MyRequestsFilterState>(default!, default!, default)
            .ReturnsForAnyArgs(new MyRequestsFilterState(RequestEntryKind.Problem));

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowKinds(cut).Should().Equal("problem"));
    }

    [Test]
    public void KindFilter_ShouldBeRememberedOnTheDevice_WhenItChanges()
    {
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)],
            issues: [Issue("Arrival")]);
        using var ctx = CreateContext();
        var storage = ctx.Services.GetRequiredService<IPageFilterStorage>();
        var cut = ctx.Render<MySpaceRequestsPage>();
        cut.WaitForAssertion(() => RowTitles(cut).Should().HaveCount(2));
        storage.DidNotReceiveWithAnyArgs().SaveAsync<MyRequestsFilterState>(default!, default!, default!, default);

        Pick(cut, "my-requests-filter-kind", "KindProblem");

        cut.WaitForAssertion(() => storage.Received().SaveAsync(
            Arg.Any<string>(),
            new MyRequestsFilterState(RequestEntryKind.Problem),
            Arg.Any<JsonTypeInfo<MyRequestsFilterState>>(),
            Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Render_ShouldLeadAnAdministratorToTheRequestsOfEverybody()
    {
        SetLists(requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)]);
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IFeatureAccessService>().GetRoleAsync().Returns(Roles.Administrator);

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='my-requests-admin-link']").GetAttribute("href").Should().Be("/admin/requests"));
    }

    [Test]
    public void Render_ShouldNotOfferTheRequestsOfEverybody_ToAUser()
    {
        SetLists(requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)]);
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IFeatureAccessService>().GetRoleAsync().Returns(Roles.User);

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowTitles(cut).Should().HaveCount(1));
        cut.FindAll("[data-testid='my-requests-admin-link']").Should().BeEmpty();
    }

    [Test]
    public void KindFilter_ShouldKeepOnlyTheProblems_AndOfferOnlyTheirStates()
    {
        SetLists(
            requests: [DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending)],
            issues: [Issue("Arrival")]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceRequestsPage>();
        cut.WaitForAssertion(() => RowTitles(cut).Should().HaveCount(2));

        Pick(cut, "my-requests-filter-kind", "KindProblem");

        cut.WaitForAssertion(() => RowKinds(cut).Should().Equal("problem"));
        cut.FindAll("[data-testid='my-requests-filter-status'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("AllStatuses", "StatusOpen", "StatusResolved", "StatusDismissed");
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
    public void RequestSheet_ShouldShowTheCount_AndWithdrawTheVoice_WhenOtherAccountsWaitToo()
    {
        var shared = DiscoveryTestSetup.Request("4", "Dune", MediaRequestStatus.Pending) with { IsOwn = true, RequesterCount = 3 };
        SetLists(requests: [shared]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"request-{shared.Id:N}"));

        cut.WaitForAssertion(() => cut.Find("[data-testid='my-request-requesters']").TextContent.Should().Be("RequestersCount(3)"));
        cut.Find(".my-request-cancel").TextContent.Should().Contain("WithdrawVoice");

        cut.Find(".my-request-cancel").Click();

        cut.WaitForAssertion(() => _service.Received(1).DeleteMediaRequestAsync(shared.Id, Arg.Any<CancellationToken>()));
        _snackbar.Received(1).Add("VoiceWithdrawn", K7Severity.Success, Arg.Any<string?>());
    }

    [Test]
    public void RequestSheet_ShouldShowNoCount_WhenTheAccountWaitsAlone()
    {
        var alone = DiscoveryTestSetup.Request("5", "Heat", MediaRequestStatus.Pending) with { IsOwn = true };
        SetLists(requests: [alone]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"request-{alone.Id:N}"));

        cut.WaitForAssertion(() => cut.Find(".my-request-cancel").TextContent.Should().Contain("CancelRequest"));
        cut.FindAll("[data-testid='my-request-requesters']").Should().BeEmpty();
    }

    [Test]
    public void Action_ShouldSaySo_WhenTheServerRefuses()
    {
        var pending = DiscoveryTestSetup.Request("1", "Arrival", MediaRequestStatus.Pending);
        SetLists(requests: [pending]);
        _service.DeleteMediaRequestAsync(pending.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException()));
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceRequestsPage>(p => p.Add(page => page.ItemKey, $"request-{pending.Id:N}"));
        cut.WaitForAssertion(() => cut.Find(".my-request-cancel").Should().NotBeNull());

        cut.Find(".my-request-cancel").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("ActionFailed", K7Severity.Error, Arg.Any<string?>()));
        RowTitles(cut).Should().Equal("Arrival");
    }

    [Test]
    public void Render_ShouldSayEverythingIsOff_WhenNothingIsEnabled_EvenWithSomethingStored()
    {
        _service = DiscoveryTestSetup.CreateService(requests: false, issues: false);
        _service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaIssueDto>)[Issue("Arrival")]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='my-requests-disabled']").Should().NotBeNull());
        cut.FindAll(Row).Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldListTheProblems_WhenOnlyProblemReportsAreOn()
    {
        _service = DiscoveryTestSetup.CreateService(requests: false, issues: true);
        _service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaIssueDto>)[Issue("Arrival")]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Arrival"));
        cut.FindAll("[data-testid='my-requests-disabled']").Should().BeEmpty();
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

    [Test]
    public void Render_ShouldSayWhichSeasonsASeriesRequestAsks_AndThatAFollowAskedIt()
    {
        var request = DiscoveryTestSetup.Request("1399", "Glass Orchard", MediaRequestStatus.Approved) with
        {
            MediaType = MediaType.Serie,
            Seasons = [2, 3],
            FromFollow = true
        };
        SetLists(requests: [request]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceRequestsPage>();

        cut.WaitForAssertion(() => cut.Find(Row).TextContent.Should().Contain("SeasonsList"));
        cut.Find("[data-testid='my-request-seasons']").TextContent.Should().Contain("SeasonsList");
        cut.Find("[data-testid='my-request-from-follow']").TextContent.Should().Contain("FromFollow");
    }
}
