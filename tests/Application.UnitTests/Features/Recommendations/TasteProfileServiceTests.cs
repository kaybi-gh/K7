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
        Of(profile, TasteAffinityKind.Director).Select(p => p.DisplayName).Should().Equal("Followed director");
    }

    [Test]
    public async Task GetAsync_ShouldKeepActor_OnlyFromThreeTitles()
    {
        var regular = _bed.AddPerson("Regular actor");
        var twice = _bed.AddPerson("Seen twice");
        var first = _bed.AddMovie("First");
        var second = _bed.AddMovie("Second");
        var third = _bed.AddMovie("Third");
        foreach (var movie in new[] { first, second, third })
        {
            _bed.AddActor(movie, regular, order: 0);
            _bed.AddCompletedState(movie);
        }

        _bed.AddActor(first, twice, order: 1);
        _bed.AddActor(second, twice, order: 1);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Actor).Select(p => p.DisplayName).Should().Equal("Regular actor");
        Of(profile, TasteAffinityKind.Director).Should().BeEmpty();

        // Recommendations still follow a person from two titles, whatever the role.
        Of(profile, TasteAffinityKind.Person).Select(p => p.DisplayName).Should().BeEquivalentTo("Regular actor", "Seen twice");
    }

    [Test]
    public async Task GetAsync_ShouldFollowAPersonAsDirectorAndAsActor_WhenTheyDoBoth()
    {
        var both = _bed.AddPerson("Actor-director");
        var movies = new[] { _bed.AddMovie("First"), _bed.AddMovie("Second"), _bed.AddMovie("Third") };
        foreach (var movie in movies)
        {
            _bed.AddDirector(movie, both);
            _bed.AddActor(movie, both, order: 0);
            _bed.AddCompletedState(movie);
        }

        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        var director = Of(profile, TasteAffinityKind.Director).Should().ContainSingle().Subject;
        var actor = Of(profile, TasteAffinityKind.Actor).Should().ContainSingle().Subject;
        var person = Of(profile, TasteAffinityKind.Person).Should().ContainSingle().Subject;
        director.Weight.Should().BeGreaterThan(actor.Weight);

        // Merged, each title counts once, for the strongest role.
        person.Weight.Should().Be(director.Weight);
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
    public async Task GetAsync_ShouldKeepVideoAndMusicApart_WhenTheyShareAGenreAndADecade()
    {
        _bed.AddCompletedState(_bed.AddMovie("Movie", ["Rock"], year: 1994));
        _bed.AddCompletedState(_bed.AddMovie("Other movie", ["Rock"], year: 1996));
        var (_, trackIds) = _bed.AddAlbum("Album", tracks: 2, genres: ["Rock"]);
        _bed.AddCompletedState(trackIds[0], playCount: 4);
        _bed.AddCompletedState(trackIds[1], playCount: 3);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        var genres = Of(profile, TasteAffinityKind.Genre);
        genres.Should().HaveCount(2).And.OnlyContain(g => g.DisplayName == "Rock");
        genres.Single(g => g.Domain == TasteDomain.Video).ItemCount.Should().Be(2);
        genres.Single(g => g.Domain == TasteDomain.Music).ItemCount.Should().Be(1);
        Of(profile, TasteAffinityKind.Decade).Should().OnlyContain(d => d.Domain == TasteDomain.Video);
        Of(profile, TasteAffinityKind.Artist).Should().BeEmpty();
        profile.SampleSize.Should().Be(3);
        profile.VideoSampleSize.Should().Be(2);
        profile.MusicSampleSize.Should().Be(1);
        profile.MusicPlayCount.Should().Be(7);
    }

    [Test]
    public async Task GetAsync_ShouldCountARatedAlbumAsMusic_WhenItWasNeverPlayedHere()
    {
        var artistId = _bed.AddArtist("Artist");
        var (albumId, _) = _bed.AddAlbum("Rated album", artistId, genres: ["Jazz"]);
        _bed.AddRating(albumId, 9);
        await _bed.SaveAsync();

        var profile = await _bed.TasteProfileService.GetAsync(_bed.UserId);

        Of(profile, TasteAffinityKind.Genre).Should().ContainSingle().Which.Domain.Should().Be(TasteDomain.Music);
        Of(profile, TasteAffinityKind.Artist).Should().ContainSingle().Which.Domain.Should().Be(TasteDomain.Music);
        profile.MusicSampleSize.Should().Be(1);
        profile.MusicPlayCount.Should().Be(0);
        profile.VideoSampleSize.Should().Be(0);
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
