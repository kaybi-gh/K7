using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class TasteProfileServiceTests
{
    private RecommendationTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new RecommendationTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetAsync_ShouldReturnEmptyProfile_WhenUserPlayedNothing()
    {
        _bed.AddMovie("Unseen", ["Drama"]);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        profile.Affinities.Should().BeEmpty();
        profile.SampleSize.Should().Be(0);
    }

    [Test]
    public async Task GetAsync_ShouldRankGenresByHowMuchTheUserPlayedThem()
    {
        _bed.AddCompletedState(_bed.AddMovie("A", ["Western"]));
        _bed.AddCompletedState(_bed.AddMovie("B", ["Western", "Comedy"]));
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        var genres = Of(profile, TasteAffinityKind.Genre);
        genres.Select(g => g.DisplayName).Should().Equal("Western", "Comedy");
        genres[0].ItemCount.Should().Be(2);
        profile.SampleSize.Should().Be(2);
    }

    [Test]
    public async Task GetAsync_ShouldCountEpisodesForTheirSerie()
    {
        var (serieId, episodeIds) = _bed.AddSerie("Serie", episodes: 3, genres: ["Crime"]);
        foreach (var episodeId in episodeIds)
            _bed.AddCompletedState(episodeId);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        var crime = Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Subject;
        crime.ItemCount.Should().Be(1);

        // Three episodes weigh 2: more than a single viewing, less than three movies.
        crime.Weight.Should().BeApproximately(2, 0.01);
        profile.ConsumedMediaIds.Should().Contain(serieId);
    }

    [Test]
    public async Task GetAsync_ShouldGiveNegativeWeight_WhenUserRatedTheTitleLow()
    {
        var movieId = _bed.AddMovie("Disliked", ["Horror"]);
        _bed.AddCompletedState(movieId);
        _bed.AddRating(movieId, 1);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Which.Weight.Should().BeNegative();
    }

    [Test]
    public async Task GetAsync_ShouldCountRatedTitle_WhenItWasNeverPlayedHere()
    {
        var movieId = _bed.AddMovie("Rated elsewhere", ["Noir"]);
        _bed.AddRating(movieId, 9);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Which.Weight.Should().BePositive();
        profile.ConsumedMediaIds.Should().Contain(movieId);
    }

    [Test]
    public async Task GetAsync_ShouldKeepPerson_OnlyWhenSeveralTitlesSupportIt()
    {
        var followed = _bed.AddPerson("Followed director");
        var oneOff = _bed.AddPerson("One-off director");
        var first = _bed.AddMovie("First");
        var second = _bed.AddMovie("Second");
        var third = _bed.AddMovie("Third");
        _bed.AddDirector(first, followed);
        _bed.AddDirector(second, followed);
        _bed.AddDirector(third, oneOff);
        _bed.AddCompletedState(first);
        _bed.AddCompletedState(second);
        _bed.AddCompletedState(third);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Person).Select(p => p.DisplayName).Should().Equal("Followed director");
    }

    [Test]
    public async Task GetAsync_ShouldCountTracksForTheirAlbumAndArtist()
    {
        var artistId = _bed.AddArtist("Artist");
        var (albumId, trackIds) = _bed.AddAlbum("Album", artistId, tracks: 2, genres: ["Jazz"]);
        _bed.AddCompletedState(trackIds[0], playCount: 4);
        _bed.AddCompletedState(trackIds[1], playCount: 3);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Artist).Should().ContainSingle().Which.EntityId.Should().Be(artistId);
        Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Which.DisplayName.Should().Be("Jazz");
        profile.ConsumedMediaIds.Should().Contain(albumId);
    }

    [Test]
    public async Task GetAsync_ShouldGiveNegativeWeight_WhenAlbumWasOnlySkipped()
    {
        var (_, trackIds) = _bed.AddAlbum("Skipped", genres: ["Metal"]);
        _bed.AddCompletedState(trackIds[0], playCount: 0, skipCount: 5);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Which.Weight.Should().BeNegative();
    }

    [Test]
    public async Task GetAsync_ShouldWeighRecentTitleMore_ThanOneFromYearsAgo()
    {
        _bed.AddCompletedState(_bed.AddMovie("Old", ["Old genre"]), lastInteractedAt: DateTime.UtcNow.AddYears(-3));
        _bed.AddCompletedState(_bed.AddMovie("Recent", ["Recent genre"]));
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Genre).Select(g => g.DisplayName).Should().Equal("Recent genre", "Old genre");
    }

    [Test]
    public async Task GetAsync_ShouldGroupTitlesByDecade()
    {
        _bed.AddCompletedState(_bed.AddMovie("A", year: 1994));
        _bed.AddCompletedState(_bed.AddMovie("B", year: 1999));
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        var decade = Of(profile, TasteAffinityKind.Decade).Should().ContainSingle().Subject;
        decade.DisplayName.Should().Be("1990");
        decade.ItemCount.Should().Be(2);
    }

    private static List<TasteAffinity> Of(TasteProfile profile, TasteAffinityKind kind) =>
        profile.Affinities.Where(a => a.Kind == kind).ToList();
}
