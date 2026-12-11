using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminUserRequestsSectionTests
{
    private static readonly Guid UserId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private IDiscoveryService _discovery = null!;
    private IK7Snackbar _snackbar = null!;
    private IK7DialogService _dialogs = null!;

    private BunitContext CreateContext(AdminUserMediaRequestsDto data)
    {
        var ctx = new BunitContext();

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(data);
        ctx.Services.AddSingleton(_discovery);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);
        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        AdminUserRequestsDialogTests.AddLocalizer<AdminUserRequestsSection>(ctx);
        AdminUserRequestsDialogTests.AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    /// <summary>The dialog of the quotas and rights answers <paramref name="result"/> when it is opened.</summary>
    private void DialogAnswers(K7DialogResult result)
    {
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(result);
        _dialogs.ShowAsync<AdminUserRequestsDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>())
            .Returns(reference);
    }

    private static IRenderedComponent<AdminUserRequestsSection> Render(BunitContext ctx, bool isAdministrator = false) =>
        ctx.Render<AdminUserRequestsSection>(p => p
            .Add(c => c.UserId, UserId)
            .Add(c => c.IsAdministrator, isAdministrator));

    [Test]
    public void Render_ShouldShowNothing_WhenDiscoverRequestsAndProblemsAreOffOnTheServer()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data(requestsEnabled: false));

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheServerFails()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());
        _discovery.GetUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<AdminUserMediaRequestsDto>(new HttpRequestException("down")));

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().BeEmpty();
    }

    [Test]
    public void Shortcut_ShouldCountTheRequests_AndOpenTheQueueFilteredOnTheAccount()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        var cut = Render(ctx);
        var shortcut = cut.Find(".user-requests__queue");
        shortcut.TextContent.Should().Contain("ViewRequests");
        shortcut.QuerySelector(".k7-chip")!.TextContent.Should().Contain("4");
        shortcut.Click();

        navigation.Uri.Should().EndWith($"/admin/requests?requester={UserId:N}");
    }

    [Test]
    public void Shortcut_ShouldCountTheProblemsWithTheRequests()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data() with { IssuesEnabled = true, IssueCount = 2 });

        var cut = Render(ctx);

        cut.Find(".user-requests__queue .k7-chip").TextContent.Should().Contain("6");
    }

    [Test]
    public void Render_ShouldOfferToConfigure_AndSayTheAccountFollowsTheServer_WithNoEditorInTheSheet()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());

        var cut = Render(ctx);

        cut.Find(".user-requests__configure").TextContent.Should().Contain("Configure");
        cut.Find("[data-testid='user-requests-summary']").TextContent.Should().Contain("SummaryServer");
        cut.FindAll("[data-testid='user-quota-movie-limit']").Should().BeEmpty("the quotas are edited in the dialog");
        cut.FindAll("[data-testid='user-rights-music']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldSayNothing_WhenTheAccountHasSettingsOfItsOwn()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data(policy: new UserMediaRequestPolicyDto { MovieRights = [] }));

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests-summary']").Should().BeEmpty("settings of the sheet of an account are its own");
    }

    [Test]
    public void Configure_ShouldOpenTheDialogWithWhatTheAccountHas()
    {
        var data = AdminUserRequestsDialogTests.Data();
        using var ctx = CreateContext(data);
        DialogAnswers(K7DialogResult.Cancel());
        var cut = Render(ctx);

        cut.Find(".user-requests__configure").Click();

        _dialogs.Received(1).ShowAsync<AdminUserRequestsDialog>(
            Arg.Is<string>(title => title.StartsWith("Configure", StringComparison.Ordinal)),
            Arg.Is<K7DialogParameters>(parameters => ReferenceEquals(parameters[nameof(AdminUserRequestsDialog.Data)], data)),
            Arg.Is<K7DialogOptions>(options => options.MaxWidth == K7DialogMaxWidth.Large && options.FullWidth));
    }

    [Test]
    public void Configure_ShouldSaveWhatTheDialogGivesBack_AndSayItNow()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());
        var policy = new UserMediaRequestPolicyDto { MusicRights = [MediaRequestRights.MusicFollow] };
        DialogAnswers(K7DialogResult.Ok(policy));
        var cut = Render(ctx);

        cut.Find(".user-requests__configure").Click();

        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(UserId, policy, Arg.Any<CancellationToken>());
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.StartsWith("Saved", StringComparison.Ordinal)), K7Severity.Success, Arg.Any<string?>());
        cut.FindAll("[data-testid='user-requests-summary']").Should().BeEmpty();
    }

    [Test]
    public void Configure_ShouldChangeNothing_WhenTheDialogIsCancelled()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());
        DialogAnswers(K7DialogResult.Cancel());
        var cut = Render(ctx);

        cut.Find(".user-requests__configure").Click();

        _discovery.DidNotReceive().UpdateUserMediaRequestPolicyAsync(
            Arg.Any<Guid>(), Arg.Any<UserMediaRequestPolicyDto>(), Arg.Any<CancellationToken>());
        cut.Find("[data-testid='user-requests-summary']").TextContent.Should().Contain("SummaryServer");
    }

    [Test]
    public void Configure_ShouldKeepWhatWasSaved_WhenTheServerRefuses()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());
        _discovery.UpdateUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<UserMediaRequestPolicyDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("refused")));
        DialogAnswers(K7DialogResult.Ok(new UserMediaRequestPolicyDto { MovieRights = [] }));
        var cut = Render(ctx);

        cut.Find(".user-requests__configure").Click();

        cut.Find("[data-testid='user-requests-summary']").TextContent.Should().Contain("SummaryServer");
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("refused")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public void Render_ShouldOnlyLinkToTheQueue_ForAnAdministrator()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data());

        var cut = Render(ctx, isAdministrator: true);

        cut.FindAll(".user-requests__queue").Should().ContainSingle();
        cut.Find("[data-testid='user-requests-admin']").TextContent.Should().Contain("AdministratorHint");
        cut.FindAll(".user-requests__configure").Should().BeEmpty();
        cut.FindAll("[data-testid='user-requests-summary']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowOnlyTheShortcut_WhenOnlyProblemReportsAreOn()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data(requestsEnabled: false) with { IssuesEnabled = true, IssueCount = 2 });

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().HaveCount(1);
        cut.FindAll(".user-requests__queue").Should().HaveCount(1);
        cut.FindAll(".user-requests__configure").Should().BeEmpty("nothing to set without requests or Discover");
        cut.FindAll("[data-testid='user-requests-summary']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldOfferToConfigure_WhenOnlyDiscoverIsOn()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data(requestsEnabled: false) with
        {
            DiscoverEnabled = true,
            SuggestedDiscoverRights = [MediaRequestRights.MovieDiscover]
        });

        var cut = Render(ctx);

        cut.FindAll(".user-requests__configure").Should().ContainSingle("the kinds of Discover of the account are set in the dialog");
        cut.Find("[data-testid='user-requests-summary']").TextContent.Should().Contain("SummaryServer");
    }

    [Test]
    public void Render_ShouldNotOfferToConfigureDiscover_ForAnAdministrator()
    {
        using var ctx = CreateContext(AdminUserRequestsDialogTests.Data(requestsEnabled: false) with
        {
            DiscoverEnabled = true,
            SuggestedDiscoverRights = [MediaRequestRights.MovieDiscover]
        });

        var cut = Render(ctx, isAdministrator: true);

        cut.FindAll(".user-requests__configure").Should().BeEmpty();
        cut.Find("[data-testid='user-requests-admin']").TextContent.Should().Contain("AdministratorHint");
    }
}
