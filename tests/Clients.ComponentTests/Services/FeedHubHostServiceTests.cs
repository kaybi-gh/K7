using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class FeedHubHostServiceTests
{
    [Test]
    public void UpdateLocation_ShouldEvictOldestNonHome_WhenMountLimitExceeded()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        sut.SetMountLimit(3);

        var home = "https://k7.local/";
        var g1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var g2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var g3 = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var g4 = Guid.Parse("44444444-4444-4444-4444-444444444444");

        sut.UpdateLocation(home);
        sut.UpdateLocation($"https://k7.local/library-groups/{g1}");
        sut.UpdateLocation($"https://k7.local/library-groups/{g2}");
        sut.UpdateLocation($"https://k7.local/explore?library-group={g3}");
        sut.UpdateLocation($"https://k7.local/library-groups/{g4}");

        var keys = sut.MountedKeys;
        keys.Should().Contain(FeedHubKey.Home);
        keys.Should().NotContain(FeedHubKey.ForLibraryGroup(g1));
        keys.Should().Contain(FeedHubKey.ForLibraryGroup(g2));
        keys.Should().Contain(FeedHubKey.ForExploreGroup(g3));
        keys.Should().Contain(FeedHubKey.ForLibraryGroup(g4));
        keys.Count(k => k.Kind != FeedHubKind.Home).Should().Be(3);
    }

    [Test]
    public void UpdateLocation_ShouldNotMount_WhenDisabled()
    {
        var sut = new FeedHubHostService();
        sut.UpdateLocation("https://k7.local/");

        sut.IsEnabled.Should().BeFalse();
        sut.IsHubRouteActive.Should().BeFalse();
        sut.MountedKeys.Should().BeEmpty();
    }

    [Test]
    public void UpdateLocation_ShouldNotEvictHome_WhenMountLimitExceeded()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        sut.SetMountLimit(1);

        sut.UpdateLocation("https://k7.local/");
        sut.UpdateLocation($"https://k7.local/library-groups/{Guid.NewGuid()}");
        sut.UpdateLocation($"https://k7.local/library-groups/{Guid.NewGuid()}");

        sut.MountedKeys.Should().Contain(FeedHubKey.Home);
        sut.MountedKeys.Count(k => k.Kind != FeedHubKind.Home).Should().Be(1);
    }

    [Test]
    public void UpdateLocation_ShouldKeepTheCardsOfExplore_WhenMountLimitExceeded()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        sut.SetMountLimit(1);

        sut.UpdateLocation("https://k7.local/explore");
        sut.ActiveKey.Should().Be(FeedHubKey.Explore);
        sut.UpdateLocation($"https://k7.local/library-groups/{Guid.NewGuid()}");
        sut.UpdateLocation($"https://k7.local/explore?library-group={Guid.NewGuid()}");

        sut.MountedKeys.Should().HaveCount(2).And.Contain(FeedHubKey.Explore);
    }

    [Test]
    public void UpdateLocation_ShouldRefreshLruOrder_WhenRevisitingKey()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        sut.SetMountLimit(2);

        var g1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var g2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var g3 = Guid.Parse("33333333-3333-3333-3333-333333333333");

        sut.UpdateLocation($"https://k7.local/library-groups/{g1}");
        sut.UpdateLocation($"https://k7.local/library-groups/{g2}");
        // Touch g1 so g2 becomes the oldest non-home.
        sut.UpdateLocation($"https://k7.local/library-groups/{g1}");
        sut.UpdateLocation($"https://k7.local/library-groups/{g3}");

        sut.MountedKeys.Should().NotContain(FeedHubKey.ForLibraryGroup(g2));
        sut.MountedKeys.Should().Contain(FeedHubKey.ForLibraryGroup(g1));
        sut.MountedKeys.Should().Contain(FeedHubKey.ForLibraryGroup(g3));
    }

    [Test]
    public void SetEnabled_ShouldReplayPendingHomeLocation_WhenEnabledAfterUpdateLocation()
    {
        var sut = new FeedHubHostService();

        // Simulates FeedHubPageHost.OnInitialized during MainLayout's async init.
        sut.UpdateLocation("https://k7.local/");

        sut.IsHubRouteActive.Should().BeFalse();
        sut.MountedKeys.Should().BeEmpty();

        sut.SetEnabled(true);

        sut.IsHubRouteActive.Should().BeTrue();
        sut.ActiveKey.Should().Be(FeedHubKey.Home);
        sut.MountedKeys.Should().ContainSingle().Which.Should().Be(FeedHubKey.Home);
    }

    [Test]
    public void UpdateLocation_ShouldNotNotify_WhenOnlyQueryChangesOnSameHubPage()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);

        var groupId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        sut.UpdateLocation($"https://k7.local/library-groups/{groupId}");

        var notifyCount = 0;
        sut.Changed += () => notifyCount++;

        sut.UpdateLocation($"https://k7.local/library-groups/{groupId}?filter=abc");
        sut.UpdateLocation($"https://k7.local/library-groups/{groupId}?filter=abc&sort=title");

        notifyCount.Should().Be(0);
        sut.ActiveKey.Should().Be(FeedHubKey.ForLibraryGroup(groupId));
        sut.IsHubRouteActive.Should().BeTrue();
    }

    [Test]
    public void UpdateLocation_ShouldKeepDiscoverMounted_WhenATitleIsOpened()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);

        sut.UpdateLocation("https://k7.local/discover?kind=series");
        sut.UpdateLocation("https://k7.local/discover/series/456");

        sut.IsHubRouteActive.Should().BeFalse("the page of a title is not kept");
        sut.ActiveKey.Should().Be(FeedHubKey.Discover, "the parked page stays laid out, with its scroll");
        sut.MountedKeys.Should().ContainSingle().Which.Should().Be(FeedHubKey.Discover);
    }

    [Test]
    public void UpdateLocation_ShouldMountTheBrowseViewAndAnArtist_WhenTheyAreOpened()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        var artist = Guid.Parse("056e4f3e-d505-4dad-8ec1-d04f521cbb56");

        sut.UpdateLocation("https://k7.local/discover/browse?type=series&genre=16");
        sut.UpdateLocation($"https://k7.local/discover/artists/{artist}");

        sut.MountedKeys.Should().Equal(FeedHubKey.DiscoverBrowse, FeedHubKey.ForDiscoverArtist(artist));
        sut.ActiveKey.Should().Be(FeedHubKey.ForDiscoverArtist(artist));
    }

    [TestCase("https://k7.local/discover/artists/not-a-mbid")]
    [TestCase("https://k7.local/discover/albums/056e4f3e-d505-4dad-8ec1-d04f521cbb56")]
    [TestCase("https://k7.local/discover/persons/31")]
    public void ShouldDelegateRoute_ShouldLeaveTheOtherPagesOfDiscoverToTheRouter(string uri)
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);

        sut.ShouldDelegateRoute(uri).Should().BeFalse();
    }

    [Test]
    public void UpdateLocation_ShouldNotNotify_WhenOnlyTheTabOfDiscoverChanges()
    {
        var sut = new FeedHubHostService();
        sut.SetEnabled(true);
        sut.UpdateLocation("https://k7.local/discover?kind=movies");
        var notifyCount = 0;
        sut.Changed += () => notifyCount++;

        sut.UpdateLocation("https://k7.local/discover?kind=series&q=dune");

        notifyCount.Should().Be(0, "a new tab or search must not mount the page again");
    }
}
