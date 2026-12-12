using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>Whether the server has a title of the provider, for the cards of Discover.</summary>
[TestFixture]
public class ExternalTitleStateResolverTests
{
    private const string Show = "456";

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<ExternalTitleStates> ResolveAsync(MediaType mediaType, string externalId) =>
        _bed.States.ResolveAsync("tmdb", [new ExternalTitleKey(mediaType, externalId)], _bed.UserId, null);

    [Test]
    public async Task Resolve_ShouldFindTheSeries_WhenTheServerHasOnlyItsLastSeasons()
    {
        var (serieId, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18), (36, 18), (37, 4));
        await _bed.SaveAsync();

        var states = await ResolveAsync(MediaType.Serie, Show);

        states.IsInCatalog(new ExternalTitleKey(MediaType.Serie, Show)).Should().BeTrue();
        states.GetAccessibleMediaId(new ExternalTitleKey(MediaType.Serie, Show)).Should().Be(serieId);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Resolve_ShouldGiveTheCopyTheAccountMayOpen_WhenTheServerHasTheSeriesTwice(bool hiddenFirst)
    {
        // Two series of the catalog under the same number: a copy the account may not open
        // (another library, a server it is shared from) must not hide the one it may open.
        Guid hidden;
        Guid shown;
        if (hiddenFirst)
        {
            (hidden, _) = _bed.AddCatalogSerie("The Simpsons", Show, (33, 2));
            (shown, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18));
        }
        else
        {
            (shown, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18));
            (hidden, _) = _bed.AddCatalogSerie("The Simpsons", Show, (33, 2));
        }

        _bed.Context.UserMediaExclusions.Add(
            new UserMediaExclusion { UserId = _bed.UserId, MediaId = hidden, IsAdminExcluded = true });
        await _bed.SaveAsync();

        var key = new ExternalTitleKey(MediaType.Serie, Show);
        var states = await ResolveAsync(MediaType.Serie, Show);

        states.IsInCatalog(key).Should().BeTrue();
        states.GetAccessibleMediaId(key).Should().Be(shown);
    }

    [Test]
    public async Task Resolve_ShouldGiveTheSpecial_WhenTheServerHasTheMovieOnlyAsASpecialTheAccountMayOpen()
    {
        // Jujutsu Kaisen 0: TheTVDB lists the movie as the second special of the series.
        var (serieId, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2), (1, 24));
        var special = episodes[0][1];
        _bed.MakeSpecialMovie(special, "810693");
        await _bed.SaveAsync();

        var key = new ExternalTitleKey(MediaType.Movie, "810693");
        var states = await ResolveAsync(MediaType.Movie, "810693");

        states.IsInCatalog(key).Should().BeFalse();
        states.GetHiddenSpecial(key).Should().BeNull();
        var copy = states.GetOpenSpecial(key);
        copy.Should().NotBeNull();
        copy!.EpisodeId.Should().Be(special);
        copy.SerieId.Should().Be(serieId);
        copy.SeasonNumber.Should().Be(0);
        copy.EpisodeNumber.Should().Be(2);
    }

    [Test]
    public async Task Resolve_ShouldHideTheSpecial_WhenTheAccountMayNotOpenIt()
    {
        var (_, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2));
        var special = episodes[0][1];
        _bed.MakeSpecialMovie(special, "810693");
        _bed.Context.UserMediaExclusions.Add(
            new UserMediaExclusion { UserId = _bed.UserId, MediaId = special, IsAdminExcluded = true });
        await _bed.SaveAsync();

        var key = new ExternalTitleKey(MediaType.Movie, "810693");
        var states = await ResolveAsync(MediaType.Movie, "810693");

        states.GetOpenSpecial(key).Should().BeNull();
        states.GetHiddenSpecial(key).Should().NotBeNull();
    }

    [Test]
    public async Task Resolve_ShouldPreferTheMovie_WhenTheServerHasItAsAMovieAndAsASpecial()
    {
        var movieId = _bed.AddCatalogMovie("Jujutsu Kaisen 0", "810693");
        var (_, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2));
        _bed.MakeSpecialMovie(episodes[0][1], "810693");
        await _bed.SaveAsync();

        var key = new ExternalTitleKey(MediaType.Movie, "810693");
        var states = await ResolveAsync(MediaType.Movie, "810693");

        states.GetAccessibleMediaId(key).Should().Be(movieId);
        states.GetOpenSpecial(key).Should().BeNull();
    }

    [Test]
    public async Task Resolve_ShouldNotReadTheTmdbNumberOfAnEpisodeAsAMovie()
    {
        // The TMDb number of an episode is not the number of a movie: only the movie link counts.
        var (_, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2));
        _bed.Catalog.AddExternalId(episodes[0][1], "tmdb", "810693");
        await _bed.SaveAsync();

        var states = await ResolveAsync(MediaType.Movie, "810693");

        states.GetOpenSpecial(new ExternalTitleKey(MediaType.Movie, "810693")).Should().BeNull();
    }

    [Test]
    public async Task Resolve_ShouldGiveTheMovieTheAccountMayOpen_WhenTheServerHasItTwice()
    {
        var hidden = _bed.AddCatalogMovie("Dune", "438631");
        var shown = _bed.AddCatalogMovie("Dune", "438631");
        _bed.Context.UserMediaExclusions.Add(
            new UserMediaExclusion { UserId = _bed.UserId, MediaId = hidden, IsAdminExcluded = true });
        await _bed.SaveAsync();

        var states = await ResolveAsync(MediaType.Movie, "438631");

        states.GetAccessibleMediaId(new ExternalTitleKey(MediaType.Movie, "438631")).Should().Be(shown);
    }

    [Test]
    public async Task ToDtos_ShouldKeepTheSeriesOnTheServer_WhenItsMissingSeasonsAreRequested()
    {
        var (serieId, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18));
        var request = _bed.AddRequest(MediaType.Serie, Show);
        request.Seasons = "1,2,3";
        await _bed.SaveAsync();
        var title = _bed.AddSerieTitle(Show, "The Simpsons", "71663", (1, 13, null), (34, 22, null), (35, 18, null));

        var dto = (await _bed.States.ToDtosAsync("tmdb", [title], _bed.UserId, null)).Single();

        // The card reads both: the series is on the server, the request is for what it lacks.
        dto.CatalogMediaId.Should().Be(serieId);
        dto.RequestStatus.Should().Be(MediaRequestStatus.Pending);
    }
}
