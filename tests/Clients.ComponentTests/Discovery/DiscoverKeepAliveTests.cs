using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.FeedHub;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>
/// Discover, its Browse view and the page of an artist are kept mounted like Home: the back
/// button from a title finds them as they were left, rows and pages already read.
/// </summary>
[TestFixture]
public class DiscoverKeepAliveTests
{
    private IDiscoveryService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.Trending,
                Items = [DiscoveryTestSetup.Title("1", "Dune"), DiscoveryTestSetup.Title("2", "Arrival"), DiscoveryTestSetup.Title("3", "Sicario")]
            }
        ]);
    }

    private BunitContext CreateContext(out IFeedHubHostService hub)
    {
        var ctx = DiscoveryTestSetup.CreateContext(_service);
        hub = ctx.Services.GetRequiredService<IFeedHubHostService>();
        hub.SetEnabled(true);
        return ctx;
    }

    [Test]
    public void Host_ShouldKeepDiscoverAndItsRows_WhileATitleIsOpen()
    {
        using var ctx = CreateContext(out var hub);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/discover?kind=movies");
        var cut = ctx.Render<FeedHubPageHost>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Dune"));

        navigation.NavigateTo("/discover/movies/1");
        cut.Find(".feed-hub-page").GetAttribute("aria-hidden").Should().Be("true", "the page is parked, not removed");
        navigation.NavigateTo("/discover?kind=movies");

        cut.WaitForAssertion(() => cut.Find(".feed-hub-page--active").TextContent.Should().Contain("Dune"));
        hub.MountedKeys.Should().ContainSingle().Which.Should().Be(FeedHubKey.Discover);
        _service.Received(1).GetDiscoveryRowsAsync(MediaType.Movie, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Host_ShouldShowThePageInTheRenderOfTheLayout_WhenGoingBack()
    {
        using var ctx = CreateContext(out _);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/discover?kind=movies");
        var cut = ctx.Render<FeedHubPageHost>(p => p.Add(h => h.Location, navigation.ToAbsoluteUri("/discover/movies/1").ToString()));
        cut.FindAll(".feed-hub-page--active").Should().BeEmpty();

        cut.Render(p => p.Add(h => h.Location, navigation.Uri));

        cut.FindAll(".feed-hub-page--active").Should().ContainSingle();
    }

    [Test]
    public void Host_ShouldKeepThePagesOfTheBrowseView_WhenTheSameAddressComesBack()
    {
        using var ctx = CreateContext(out _);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/discover/browse?type=series");
        var cut = ctx.Render<FeedHubPageHost>();
        cut.WaitForAssertion(() => _service.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IDiscoveryService.BrowseExternalTitlesAsync)).Should().BeGreaterThan(0));
        var reads = BrowseReads();

        navigation.NavigateTo("/discover/series/456");
        navigation.NavigateTo("/discover/browse?type=series");

        cut.WaitForAssertion(() => cut.FindAll(".feed-hub-page--active").Should().ContainSingle());
        BrowseReads().Should().Be(reads, "going back shows the pages already read");
    }

    [Test]
    public void Host_ShouldReadTheBrowseViewAgain_WhenALinkBringsOtherFilters()
    {
        using var ctx = CreateContext(out _);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/discover/browse?type=series");
        var cut = ctx.Render<FeedHubPageHost>();
        cut.WaitForAssertion(() => BrowseReads().Should().BeGreaterThan(0));
        var reads = BrowseReads();

        navigation.NavigateTo("/discover");
        navigation.NavigateTo("/discover/browse?type=series&period=upcoming");

        cut.WaitForAssertion(() => BrowseReads().Should().BeGreaterThan(reads));
        _service.Received().BrowseExternalTitlesAsync(
            Arg.Is<ExternalBrowseRequest>(r => r.Period == ExternalBrowsePeriod.Upcoming), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldDrawNothing_WhenTheHostKeepsThePage()
    {
        using var ctx = CreateContext(out _);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/discover");

        var cut = ctx.Render<DiscoverRoute>();

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Route_ShouldDrawThePage_WhenTheHostIsOff()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/discover");

        var cut = ctx.Render<DiscoverRoute>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Dune"));
    }

    private int BrowseReads() =>
        _service.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IDiscoveryService.BrowseExternalTitlesAsync));
}
