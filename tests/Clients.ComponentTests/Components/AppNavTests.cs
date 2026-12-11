using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Players;
using K7.Clients.Shared.UI.Layout;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Components;

/// <summary>
/// The top bar: which section is lit, and "My requests" in the menu of the avatar with the
/// number of requests that have news, added to the number the avatar already showed.
/// </summary>
[TestFixture]
public class AppNavTests
{
    private IDiscoveryService _discovery = null!;
    private MyRequestsNewsService _news = null!;

    private BunitContext CreateContext(bool requests, bool issues = false, int news = 0, int toHandle = 0, bool admin = false)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var auth = ctx.AddAuthorization();
        auth.SetAuthorized("camille");
        if (admin)
            auth.SetRoles("Administrator");

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { RequestsEnabled = requests, IssuesEnabled = issues });
        _discovery.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>()).Returns(new MediaRequestNewsDto { Count = news, ToHandle = toHandle });

        var hub = new K7HubClient(NullLogger<K7HubClient>.Instance);
        _news = new MyRequestsNewsService(_discovery, hub);
        var musicSessions = Substitute.For<IMusicSessionApi>();
        musicSessions.GetMusicSessionsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MusicSessionSummaryDto>)[]);

        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(hub);
        ctx.Services.AddSingleton(_news);
        ctx.Services.AddSingleton(new ThemeService());
        ctx.Services.AddSingleton(new NowPlayingService(hub, Substitute.For<IDeviceStorageService>()));
        ctx.Services.AddSingleton(musicSessions);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<ICustomAuthenticationStateProvider>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        ctx.Services.AddSingleton(Substitute.For<ILocalUserService>());
        ctx.Services.AddSingleton(Substitute.For<ISyncPlayService>());
        ctx.Services.AddSingleton(Substitute.For<ISharedProfileSessionService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.ComponentFactories.AddStub<MiniMusicPlayer>();
        return ctx;
    }

    private static string? AvatarBadge(IRenderedComponent<AppNav> cut) =>
        cut.FindAll(".app-nav-avatar-btn .k7-badge").SingleOrDefault()?.TextContent.Trim();

    [Test]
    public void Render_ShouldOfferMyRequestsWithItsCount_WhenTheAccountHasNews()
    {
        using var ctx = CreateContext(requests: true, news: 2);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='app-nav-my-requests']").GetAttribute("href").Should().Be("/requests"));
        cut.Find("[data-testid='app-nav-my-requests'] .k7-menu-item-count").TextContent.Trim().Should().Be("2");
        AvatarBadge(cut).Should().Be("2");
    }

    [Test]
    public void Render_ShouldOfferTheQueueWithWhatWaits_WhenTheAccountIsAnAdministrator()
    {
        using var ctx = CreateContext(requests: true, news: 1, toHandle: 4, admin: true);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='app-nav-requests-to-handle']").GetAttribute("href").Should().Be("/admin/requests"));
        cut.Find("[data-testid='app-nav-requests-to-handle'] .k7-menu-item-count").TextContent.Trim().Should().Be("4");
        cut.Find("[data-testid='app-nav-my-requests'] .k7-menu-item-count").TextContent.Trim().Should().Be("1");
        AvatarBadge(cut).Should().Be("5", "the avatar adds what waits for the account, news and decisions");
    }

    [Test]
    public void Render_ShouldOfferTheQueueWithoutACount_WhenNothingWaits()
    {
        using var ctx = CreateContext(requests: true, admin: true);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='app-nav-requests-to-handle']").Should().ContainSingle());
        cut.FindAll("[data-testid='app-nav-requests-to-handle'] .k7-menu-item-count").Should().BeEmpty();
        AvatarBadge(cut).Should().BeNull();
    }

    [Test]
    public void Render_ShouldNotOfferTheQueue_WhenTheAccountIsNotAnAdministrator()
    {
        using var ctx = CreateContext(requests: true, toHandle: 4);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='app-nav-my-requests']").Should().ContainSingle());
        cut.FindAll("[data-testid='app-nav-requests-to-handle']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldOfferMyRequestsWithoutACount_WhenNothingIsNew()
    {
        using var ctx = CreateContext(requests: true);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='app-nav-my-requests']").Should().ContainSingle());
        cut.FindAll("[data-testid='app-nav-my-requests'] .k7-menu-item-count").Should().BeEmpty();
        AvatarBadge(cut).Should().BeNull();
    }

    [Test]
    public void Render_ShouldOfferMyRequests_WhenOnlyProblemReportsAreOn()
    {
        using var ctx = CreateContext(requests: false, issues: true);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='app-nav-my-requests']").Should().ContainSingle());
    }

    [Test]
    public void Render_ShouldNotOfferMyRequests_WhenTheAccountMayNotUseThem()
    {
        using var ctx = CreateContext(requests: false);

        var cut = ctx.Render<AppNav>();

        cut.WaitForAssertion(() => _discovery.Received().GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()));
        cut.FindAll("[data-testid='app-nav-my-requests']").Should().BeEmpty();
        AvatarBadge(cut).Should().BeNull();
    }

    [Test]
    public void Render_ShouldClearTheBadge_WhenMyRequestsIsOpened()
    {
        using var ctx = CreateContext(requests: true, news: 3);
        var cut = ctx.Render<AppNav>();
        cut.WaitForAssertion(() => AvatarBadge(cut).Should().Be("3"));

        using (_news.BeginViewing())
        {
            cut.WaitForAssertion(() => AvatarBadge(cut).Should().BeNull());
        }

        cut.FindAll("[data-testid='app-nav-my-requests'] .k7-menu-item-count").Should().BeEmpty();
        _discovery.Received(1).MarkMyMediaRequestsSeenAsync(Arg.Any<CancellationToken>());
    }

    [TestCase("/explore", "app-nav-item--explore")]
    [TestCase("/discover", "app-nav-item--explore")]
    [TestCase("/discover/browse?kind=movies", "app-nav-item--explore")]
    [TestCase("/discover/movies/10", "app-nav-item--explore")]
    [TestCase("/my-space/playlists", "app-nav-item--myspace")]
    public void Render_ShouldLightTheSectionOfThePage(string address, string section)
    {
        using var ctx = CreateContext(requests: false);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        var cut = ctx.Render<AppNav>();

        cut.FindAll(".app-nav-main a.active").Should().ContainSingle()
            .Which.ClassList.Should().Contain(section);
    }

    [Test]
    public void Render_ShouldLightNoSection_WhenMyRequestsIsOpen()
    {
        using var ctx = CreateContext(requests: true);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/requests");

        var cut = ctx.Render<AppNav>();

        cut.FindAll(".app-nav-main a.active").Should().BeEmpty();
    }
}
