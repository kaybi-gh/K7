using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Features.Stats.Queries.GetDiscoveryStats;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Stats;

[TestFixture]
public class GetDiscoveryStatsTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<DiscoveryStatsDto> Run(GetDiscoveryStatsQuery query) =>
        new GetDiscoveryStatsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.States, _bed.Time, _bed.Names)
            .Handle(query, CancellationToken.None);

    private DateTimeOffset Ago(TimeSpan span) => _bed.Time.GetUtcNow() - span;

    [Test]
    public async Task Handle_ShouldCountAnArtistRequestOnce_AndTheAlbumsAFollowAskedForApart()
    {
        var artist = _bed.AddRequest(MediaType.MusicArtist, "artist-1", MediaRequestStatus.Available);
        artist.FollowNewReleases = true;
        _bed.AddRequest(MediaType.MusicAlbum, "album-1", MediaRequestStatus.Approved).ParentRequestId = artist.Id;
        var fresh = _bed.AddRequest(MediaType.MusicAlbum, "album-2", MediaRequestStatus.Approved);
        fresh.ParentRequestId = artist.Id;
        fresh.FromFollow = true;
        _bed.AddRequest(MediaType.MusicAlbum, "album-3");
        _bed.AddRequest(MediaType.MusicArtist, "artist-2").FollowNewReleases = true;
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.TotalRequests.Should().Be(4);
        stats.ArtistRequests.Should().Be(2);
        stats.AlbumRequests.Should().Be(2);
        stats.FollowedArtists.Should().Be(1, "a follow nobody accepted yet follows nothing");
    }

    [Test]
    public async Task Handle_ShouldCountRequestsByStatusAndType_WithTheTitlesTheServerNowHasAsAvailable()
    {
        _bed.AddCatalogMovie("Here", "2");
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Approved);
        _bed.AddRequest(MediaType.Movie, "3", MediaRequestStatus.Declined);
        _bed.AddRequest(MediaType.Movie, "4", MediaRequestStatus.Available);
        _bed.AddRequest(MediaType.Serie, "5");
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.RequestsShown.Should().BeTrue();
        stats.TotalRequests.Should().Be(5);
        stats.MovieRequests.Should().Be(4);
        stats.SerieRequests.Should().Be(1);
        stats.AvailableRequests.Should().Be(2);
        stats.RequestsByStatus.Should().Equal(
            new DiscoveryStatusCountDto(MediaRequestStatus.Pending, 2),
            new DiscoveryStatusCountDto(MediaRequestStatus.Available, 2),
            new DiscoveryStatusCountDto(MediaRequestStatus.Declined, 1));
    }

    [Test]
    public async Task Handle_ShouldKeepOnlyTheRequestsOfThePeriod()
    {
        _bed.AddRequest(MediaType.Movie, "1", requestedAt: Ago(TimeSpan.FromDays(2)));
        _bed.AddRequest(MediaType.Movie, "2", requestedAt: Ago(TimeSpan.FromDays(20)));
        _bed.AddRequest(MediaType.Movie, "3", requestedAt: Ago(TimeSpan.FromDays(200)));
        await _bed.SaveAsync();

        (await Run(new GetDiscoveryStatsQuery("week"))).TotalRequests.Should().Be(1);
        (await Run(new GetDiscoveryStatsQuery("month"))).TotalRequests.Should().Be(2);
        (await Run(new GetDiscoveryStatsQuery("year"))).TotalRequests.Should().Be(3);
        (await Run(new GetDiscoveryStatsQuery("all"))).TotalRequests.Should().Be(3);

        var custom = await Run(new GetDiscoveryStatsQuery(
            "custom",
            From: new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
            To: new DateTime(2026, 5, 20, 0, 0, 0, DateTimeKind.Utc)));
        custom.TotalRequests.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldSplitTheAcceptedRequests_BetweenAServiceAndAnAdministrator()
    {
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Approved).FulfillerName = "radarr";
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Available).FulfillerName = "radarr";
        _bed.AddRequest(MediaType.Movie, "3", MediaRequestStatus.Approved);
        _bed.AddRequest(MediaType.Movie, "4");
        _bed.AddRequest(MediaType.Movie, "5", MediaRequestStatus.Declined);
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.AutomaticRequests.Should().Be(2);
        stats.ManualRequests.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldAverageTheTimeBetweenTheRequestAndTheTitleBeingThere()
    {
        var first = _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Available, requestedAt: Ago(TimeSpan.FromHours(30)));
        first.AvailableAt = first.RequestedAt.AddHours(10);
        var second = _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Available, requestedAt: Ago(TimeSpan.FromHours(30)));
        second.AvailableAt = second.RequestedAt.AddHours(21);
        _bed.AddRequest(MediaType.Movie, "3");
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.AverageHoursToAvailable.Should().Be(15.5);
    }

    [Test]
    public async Task Handle_ShouldGiveNoAverage_WhenNothingArrived()
    {
        _bed.AddRequest(MediaType.Movie, "1");
        await _bed.SaveAsync();

        (await Run(new GetDiscoveryStatsQuery())).AverageHoursToAvailable.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldListEveryDayOfThePeriod_WithTheEmptyOnes()
    {
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2");
        _bed.AddRequest(MediaType.Movie, "3", requestedAt: Ago(TimeSpan.FromDays(2)));
        await _bed.SaveAsync();

        var points = (await Run(new GetDiscoveryStatsQuery("week"))).RequestsOverTime;

        points.Should().HaveCount(8);
        points[0].Date.Should().Be(new DateOnly(2026, 5, 25));
        points[^1].Should().Be(new DiscoveryStatsPointDto(new DateOnly(2026, 6, 1), 2));
        points[^3].Should().Be(new DiscoveryStatsPointDto(new DateOnly(2026, 5, 30), 1));
        points.Sum(p => p.Count).Should().Be(3);
    }

    [Test]
    public async Task Handle_ShouldCountByMonth_WhenThePeriodIsLong()
    {
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2", requestedAt: new DateTimeOffset(2026, 1, 20, 8, 0, 0, TimeSpan.Zero));
        _bed.AddRequest(MediaType.Movie, "3", requestedAt: new DateTimeOffset(2026, 1, 25, 8, 0, 0, TimeSpan.Zero));
        await _bed.SaveAsync();

        var points = (await Run(new GetDiscoveryStatsQuery("all"))).RequestsOverTime;

        points.Select(p => p.Date).Should().Equal(
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1),
            new DateOnly(2026, 4, 1), new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 1));
        points.Select(p => p.Count).Should().Equal(2, 0, 0, 0, 0, 1);
    }

    [Test]
    public async Task Handle_ShouldGiveOnlyTheFiguresOfTheSignedInAccount_WithoutTheServerRankings()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2", userId: other);
        _bed.AddWish(MediaType.Movie, "3");
        _bed.AddWish(MediaType.Movie, "4", other);
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.TotalRequests.Should().Be(1);
        stats.WishTitles.Should().Be(1);
        stats.TopRequesters.Should().BeEmpty();
        stats.MostWanted.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldRefuseTheServerFigures_ToAnAccountThatIsNotAnAdministrator()
    {
        var act = () => Run(new GetDiscoveryStatsQuery(GlobalStats: true));

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenNobodyIsSignedIn()
    {
        _bed.CurrentUser.Id.Returns((Guid?)null);

        var act = () => Run(new GetDiscoveryStatsQuery());

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldRankTheAccountsThatAskTheMost_ForTheWholeServer()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "1", userId: other);
        _bed.AddRequest(MediaType.Movie, "2", userId: other);
        _bed.AddRequest(MediaType.Movie, "3");
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var stats = await Run(new GetDiscoveryStatsQuery(GlobalStats: true));

        stats.TotalRequests.Should().Be(3);
        stats.TopRequesters.Select(r => (r.UserId, r.Count)).Should().Equal((other, 2), (_bed.UserId, 1));
    }

    [Test]
    public async Task Handle_ShouldRankTheTitlesTheMostAccountsWait_WithoutTheOnesHereOrDeclined()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddCatalogMovie("Here", "9");

        // Title 1: asked by one account and kept by another. Title 2: one account, twice over.
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddWish(MediaType.Movie, "1", other);
        _bed.AddRequest(MediaType.Movie, "2");
        _bed.AddWish(MediaType.Movie, "2");
        _bed.AddRequest(MediaType.Movie, "3", MediaRequestStatus.Declined);
        _bed.AddWish(MediaType.Movie, "9");
        _bed.AddWish(MediaType.Movie, "9", other);
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var stats = await Run(new GetDiscoveryStatsQuery(GlobalStats: true));

        stats.MostWanted.Select(t => (t.ExternalId, t.UserCount)).Should().Equal(("1", 2), ("2", 1));
        stats.MostWanted[0].MediaType.Should().Be(MediaType.Movie);
        stats.MostWanted[0].Title.Should().Be("Title 1");
    }

    [Test]
    public async Task Handle_ShouldNarrowTheServerFiguresToOneAccount_WhenAskedTo()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "1", userId: other);
        _bed.AddRequest(MediaType.Movie, "2");
        _bed.AddWish(MediaType.Movie, "3", other);
        _bed.AddWish(MediaType.Movie, "4");
        _bed.AddWish(MediaType.Movie, "5");
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var stats = await Run(new GetDiscoveryStatsQuery(UserId: other, GlobalStats: true));

        stats.TotalRequests.Should().Be(1);
        stats.WishTitles.Should().Be(1);
        stats.TopRequesters.Should().BeEmpty();
        stats.MostWanted.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldCountTheWishTitlesOnce_AndTheOnesTheServerNowHas()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddCatalogMovie("Here", "1");
        _bed.AddWish(MediaType.Movie, "1");
        _bed.AddWish(MediaType.Movie, "1", other);
        _bed.AddWish(MediaType.Movie, "2");
        _bed.AddWish(MediaType.Serie, "2", other);
        await _bed.SaveAsync();

        var own = await Run(new GetDiscoveryStatsQuery());
        _bed.SetRole(Roles.Administrator);
        var server = await Run(new GetDiscoveryStatsQuery(GlobalStats: true));

        own.WishesShown.Should().BeTrue();
        own.WishTitles.Should().Be(2);
        own.WishesInCatalog.Should().Be(1);
        server.WishTitles.Should().Be(3);
        server.WishesInCatalog.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldShowNothing_WhenRequestsAreOffAndNoTitleIsWished()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = false };

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.RequestsShown.Should().BeFalse();
        stats.WishesShown.Should().BeFalse();
        stats.WishTitles.Should().Be(0);
        stats.TotalRequests.Should().Be(0);
    }

    [Test]
    public async Task Handle_ShouldShowTheWishes_WhenRequestsAreOff()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = false };
        _bed.AddWish(MediaType.Movie, "1");
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.RequestsShown.Should().BeFalse();
        stats.WishesShown.Should().BeTrue();
        stats.WishTitles.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldCountAWishThatArrived_AsATitleTheServerNowHas()
    {
        var mediaId = _bed.AddCatalogMovie("Here", "1");
        _bed.AddWish(MediaType.Movie, "1", mediaId: mediaId);
        await _bed.SaveAsync();

        var stats = await Run(new GetDiscoveryStatsQuery());

        stats.WishTitles.Should().Be(1);
        stats.WishesInCatalog.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldStillShowTheRequests_WhenTheyWereTurnedOffAfterSomeWereMade()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = false };
        _bed.AddRequest(MediaType.Movie, "1");
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var own = await Run(new GetDiscoveryStatsQuery());
        var server = await Run(new GetDiscoveryStatsQuery(GlobalStats: true));

        own.RequestsShown.Should().BeTrue();
        own.TotalRequests.Should().Be(1);
        server.RequestsShown.Should().BeTrue();
    }
}
