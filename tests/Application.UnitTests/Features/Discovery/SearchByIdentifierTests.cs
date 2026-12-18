using K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class SearchByIdentifierTests
{
    private const string Artist = "801b4b13-24d8-4293-94bd-21c5b4bc420e";

    private DiscoveryTestBed _bed = null!;
    private SearchExternalTitlesQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _handler = new SearchExternalTitlesQueryHandler(
            _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<IReadOnlyList<ExternalTitleDto>> SearchAsync(string query, bool music = false) =>
        _handler.Handle(new SearchExternalTitlesQuery(query, music), CancellationToken.None);

    [Test]
    public async Task Search_ShouldGiveTheMovieAndTheSerie_WhenBothHaveTheNumber()
    {
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        _bed.AddTitle(MediaType.Serie, "603", "Another show");

        var results = await SearchAsync("tmdb:603");

        results.Select(r => r.Title).Should().Equal("The Matrix", "Another show");
        await _bed.Provider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Search_ShouldReadTheTitleAtTmdb_WhenTheIdentifierIsFromImdb()
    {
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        _bed.TmdbIds.FindAsync(MediaType.Movie, "imdb", "tt0133093", Arg.Any<CancellationToken>()).Returns("603");

        var results = await SearchAsync("imdb:tt0133093");

        results.Should().ContainSingle().Which.Title.Should().Be("The Matrix");
    }

    [Test]
    public async Task Search_ShouldGiveNothing_WhenTheLookupFails()
    {
        _bed.TmdbIds.FindAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<string?>(_ => throw new HttpRequestException("down"));

        (await SearchAsync("tvdb:81189")).Should().BeEmpty();
    }

    [Test]
    public async Task Search_ShouldGiveTheArtist_WhenTheAddressOfItsPageIsPasted()
    {
        _bed.AddMusicArtist(Artist, "TeddyBear");

        var results = await SearchAsync($"https://musicbrainz.org/artist/{Artist}", music: true);

        results.Should().ContainSingle().Which.Title.Should().Be("TeddyBear");
        await _bed.MusicProvider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Search_ShouldAskNothing_WhenTheIdentifierIsOfTheOtherSource()
    {
        (await SearchAsync($"mbid:{Artist}")).Should().BeEmpty();
        (await SearchAsync("tmdb:603", music: true)).Should().BeEmpty();

        await _bed.Provider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _bed.MusicProvider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Search_ShouldLeaveOutAKindThatIsNotInDiscover()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = true, SerieDiscoverEnabled = false };
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        _bed.AddTitle(MediaType.Serie, "603", "Another show");

        (await SearchAsync("tmdb:603")).Select(r => r.Title).Should().Equal("The Matrix");
    }

    [Test]
    public async Task Search_ShouldHideAnAdultTitle_WhenItIsNamedByItsIdentifier()
    {
        _bed.AddTitle(MediaType.Movie, "603", "Adult", adult: true);

        (await SearchAsync("tmdb:603")).Should().BeEmpty();
    }
}
