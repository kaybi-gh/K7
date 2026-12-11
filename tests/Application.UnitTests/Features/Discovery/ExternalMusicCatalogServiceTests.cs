using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class ExternalMusicCatalogServiceTests
{
    private const string ArtistId = "00000000-0000-4000-8000-000000000001";

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private static ExternalTitle Artist(string name) => new(MediaType.MusicArtist, ArtistId, name, null, null, null, null, null);

    private static Task<IReadOnlyList<ExternalTitle>> List(params ExternalTitle[] titles) =>
        Task.FromResult<IReadOnlyList<ExternalTitle>>(titles);

    [Test]
    public async Task GetTrendingArtists_ShouldGiveTheOldListAtOnce_AndReadANewOneBehind()
    {
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(List(Artist("Old")));
        (await _bed.Music.GetTrendingArtistsAsync()).Single().Title.Should().Be("Old");

        // The list got old, and its source now takes its time.
        var slow = new TaskCompletionSource<IReadOnlyList<ExternalTitle>>();
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(slow.Task);
        _bed.Time.Advance(TimeSpan.FromDays(2));

        (await _bed.Music.GetTrendingArtistsAsync()).Single().Title.Should().Be("Old", "nobody waits for a list that is already there");

        slow.SetResult([Artist("New")]);
        await Eventually(async () => (await _bed.Music.GetTrendingArtistsAsync()).Single().Title == "New");
    }

    [Test]
    public async Task GetTrendingArtists_ShouldKeepTheOldList_WhenTheSourceFails()
    {
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(List(Artist("Old")));
        await _bed.Music.GetTrendingArtistsAsync();
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ExternalTitle>>>(_ => throw new HttpRequestException("down"));
        _bed.Time.Advance(TimeSpan.FromDays(2));

        await _bed.Music.GetTrendingArtistsAsync();
        await Eventually(() => Task.FromResult(_bed.MusicProvider.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IExternalMusicCatalogProvider.GetTrendingArtistsAsync)) == 2));

        (await _bed.Music.GetTrendingArtistsAsync()).Single().Title.Should().Be("Old");
    }

    [Test]
    public async Task GetTrendingArtists_ShouldReadOnce_WhenTwoCallersAskTogether_AndGoOnWhenOneLeaves()
    {
        var slow = new TaskCompletionSource<IReadOnlyList<ExternalTitle>>();
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(slow.Task);
        using var leaving = new CancellationTokenSource();

        var first = _bed.Music.GetTrendingArtistsAsync(leaving.Token);
        var second = _bed.Music.GetTrendingArtistsAsync();
        await leaving.CancelAsync();
        var left = async () => await first;
        await left.Should().ThrowAsync<OperationCanceledException>();

        slow.SetResult([Artist("Found")]);

        (await second).Single().Title.Should().Be("Found");
        await _bed.MusicProvider.Received(1).GetTrendingArtistsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Warm_ShouldReadTheListsOfEverybodyOnce_SoThatThePageDoesNotWaitForThem()
    {
        _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(List(Artist("Ahead")));
        _bed.MusicProvider.GetTrendingAlbumsAsync(Arg.Any<CancellationToken>()).Returns(List());
        _bed.MusicProvider.GetPopularArtistsAsync(Arg.Any<CancellationToken>()).Returns(List());
        _bed.MusicProvider.GetFreshReleasesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(List());

        await _bed.Music.WarmAsync();
        await _bed.Music.WarmAsync();

        (await _bed.Music.GetTrendingArtistsAsync()).Single().Title.Should().Be("Ahead");
        await _bed.MusicProvider.Received(1).GetTrendingArtistsAsync(Arg.Any<CancellationToken>());
        await _bed.MusicProvider.Received(1).GetTrendingAlbumsAsync(Arg.Any<CancellationToken>());
        await _bed.MusicProvider.Received(1).GetPopularArtistsAsync(Arg.Any<CancellationToken>());
        await _bed.MusicProvider.Received(1).GetFreshReleasesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetDetails_ShouldTellAFailureFromATitleThatDoesNotExist()
    {
        _bed.MusicProvider.GetDetailsAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns<Task<ExternalTitleDetails?>>(_ => throw new HttpRequestException("down"));

        (await _bed.Music.GetDetailsAsync(MediaType.MusicArtist, ArtistId)).Should().BeNull();
        _bed.Music.CouldNotRead(MediaType.MusicArtist, ArtistId).Should().BeTrue();

        // A moment later the source answers again, and the artist is read.
        _bed.AddMusicArtist(ArtistId, "Daft Punk");
        _bed.Time.Advance(TimeSpan.FromMinutes(1));
        await Eventually(async () => (await _bed.Music.GetDetailsAsync(MediaType.MusicArtist, ArtistId))?.Title.Title == "Daft Punk");
        _bed.Music.CouldNotRead(MediaType.MusicArtist, ArtistId).Should().BeFalse();
    }

    [Test]
    public async Task GetExternalTitle_ShouldSayTheSourceIsAway_NotThatTheTitleDoesNotExist()
    {
        _bed.MusicProvider.GetDetailsAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns<Task<ExternalTitleDetails?>>(_ => throw new HttpRequestException("down"));
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var act = () => handler.Handle(new GetExternalTitleQuery(MediaType.MusicArtist, ArtistId), CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    private static async Task Eventually(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (await condition())
                return;

            await Task.Delay(10);
        }

        Assert.Fail("The condition never came true");
    }
}
