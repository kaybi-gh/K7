using K7.Server.Application.Features.Recommendations.Services;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class MediaSimilarityServiceTests
{
    private RecommendationTestBed _bed = null!;
    private MediaSimilarityService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new RecommendationTestBed();
        _service = new MediaSimilarityService(
            _bed.Context,
            _bed.Engine,
            _bed.ProviderSource,
            new ServerActivityPrivacy(_bed.Context, _bed.Cache));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldPutProviderListFirstThenContentNeighbours_WhenCatalogHasFewListedTitles()
    {
        var title = _bed.AddMovie("Title", ["Heist"]);
        var listed = _bed.AddMovie("Listed by the provider");
        var sameGenre = _bed.AddMovie("Same rare genre", ["Heist"]);
        var unrelated = _bed.AddMovie("Unrelated", ["Romance"]);
        _bed.AddProviderRecommendation(title, listed, "100");
        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(title, _bed.UserId, null, 20);

        result.Should().Equal(listed, sameGenre);
        result.Should().NotContain([title, unrelated]);
    }

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldKeepPlayedTitlesAndDropUnplayableOnes()
    {
        var title = _bed.AddMovie("Title", ["Heist"]);
        var played = _bed.AddMovie("Played", ["Heist"]);
        var noFile = _bed.AddMovie("No file", ["Heist"], playable: false);
        _bed.AddCompletedState(played);
        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(title, _bed.UserId, null, 20);

        result.Should().Equal(played);
        result.Should().NotContain(noFile);
    }

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldRankSharedDirectorAboveSharedCommonGenre()
    {
        var director = _bed.AddPerson("Director");
        var title = _bed.AddMovie("Title", ["Drama"]);
        var sameDirector = _bed.AddMovie("Same director");
        var sameGenre = _bed.AddMovie("Same genre", ["Drama"]);
        _bed.AddMovie("Drama 2", ["Drama"]);
        _bed.AddMovie("Drama 3", ["Drama"]);
        _bed.AddDirector(title, director);
        _bed.AddDirector(sameDirector, director);
        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(title, _bed.UserId, null, 20);

        result.ToList().IndexOf(sameDirector).Should().Be(0);
        result.Should().Contain(sameGenre);
    }

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldUseWhatOtherViewersFinished_OnlyWhenTwoUsersSupportIt()
    {
        var title = _bed.AddMovie("Title");
        var bothFinished = _bed.AddMovie("Both finished");
        var oneFinished = _bed.AddMovie("One finished");
        var first = _bed.AddOtherUser();
        var second = _bed.AddOtherUser();
        foreach (var user in (Guid[])[first, second])
        {
            _bed.AddCompletedState(title, userId: user);
            _bed.AddCompletedState(bothFinished, userId: user);
        }

        _bed.AddCompletedState(oneFinished, userId: first);
        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(title, _bed.UserId, null, 20);

        result.Should().Equal(bothFinished);
    }

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldIgnoreViewersWhoOptedOutOfServerActivity()
    {
        var title = _bed.AddMovie("Title");
        var other = _bed.AddMovie("Other");
        var first = _bed.AddOtherUser();
        var optedOut = _bed.AddOtherUser(contributesToServerActivity: false);
        foreach (var user in (Guid[])[first, optedOut])
        {
            _bed.AddCompletedState(title, userId: user);
            _bed.AddCompletedState(other, userId: user);
        }

        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(title, _bed.UserId, null, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetSimilarMediaIdsAsync_ShouldReturnNothing_WhenMediaIsNotAMovieOrASerie()
    {
        var (album, _) = _bed.AddAlbum("Album", genres: ["Rock"]);
        _bed.AddAlbum("Other album", genres: ["Rock"]);
        await _bed.SaveAsync();

        var result = await _service.GetSimilarMediaIdsAsync(album, _bed.UserId, null, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetSamePersonTitlesAsync_ShouldReturnOtherTitlesOfTheDirectorNewestFirst()
    {
        var director = _bed.AddPerson("Jane Doe");
        var title = _bed.AddMovie("Title", year: 2020);
        var older = _bed.AddMovie("Older", year: 1999);
        var newer = _bed.AddMovie("Newer", year: 2015);
        foreach (var movie in (Guid[])[title, older, newer])
            _bed.AddDirector(movie, director);
        await _bed.SaveAsync();

        var result = await _service.GetSamePersonTitlesAsync(title, _bed.UserId, null, 20);

        result.Should().NotBeNull();
        result!.PersonId.Should().Be(director);
        result.PersonName.Should().Be("Jane Doe");
        result.MediaIds.Should().Equal(newer, older);
    }

    [Test]
    public async Task GetSamePersonTitlesAsync_ShouldReturnNull_WhenCatalogHoldsASingleOtherTitle()
    {
        var director = _bed.AddPerson("Jane Doe");
        var title = _bed.AddMovie("Title");
        var other = _bed.AddMovie("Other");
        _bed.AddDirector(title, director);
        _bed.AddDirector(other, director);
        await _bed.SaveAsync();

        var result = await _service.GetSamePersonTitlesAsync(title, _bed.UserId, null, 20);

        result.Should().BeNull();
    }

    [Test]
    public async Task GetSamePersonTitlesAsync_ShouldReturnNull_WhenTitleHasNoDirector()
    {
        var title = _bed.AddMovie("Title");
        await _bed.SaveAsync();

        var result = await _service.GetSamePersonTitlesAsync(title, _bed.UserId, null, 20);

        result.Should().BeNull();
    }
}
