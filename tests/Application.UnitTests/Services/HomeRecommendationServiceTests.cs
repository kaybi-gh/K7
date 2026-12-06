using K7.Server.Application.UnitTests.Features.Recommendations;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Services;

[TestFixture]
public class HomeRecommendationServiceTests
{
    private RecommendationTestBed _bed = null!;
    private Guid _seedMovieId;
    private Guid _candidateMovieId;

    [SetUp]
    public void SetUp()
    {
        _bed = new RecommendationTestBed();
        _seedMovieId = _bed.AddMovie("Seed");
        _candidateMovieId = _bed.AddMovie("Candidate");
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreIncompleteSessions()
    {
        _bed.Context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            MediaId = _seedMovieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            StoppedAt = DateTime.UtcNow.AddMinutes(-4),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 5,
            State = PlaybackState.Ended
        });
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldSeedFromCompletedSessions()
    {
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-1));
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreIncompleteUserMediaStates()
    {
        _bed.Context.UserMediaStates.Add(new UserMediaState
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            MediaId = _seedMovieId,
            LastInteractedAt = DateTime.UtcNow,
            IsCompleted = false,
        });
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldSeedFromSerie_WhenEpisodeCompleted()
    {
        var (serieId, episodeIds) = _bed.AddSerie("Serie");
        _bed.AddCompletedSession(episodeIds[0], DateTime.UtcNow.AddHours(-1));
        _bed.AddProviderRecommendation(serieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetBecauseYouWatchedMediaIdsAsync_ShouldSeedFromSerie_WhenEpisodeCompleted()
    {
        var (serieId, episodeIds) = _bed.AddSerie("Serie");
        _bed.AddCompletedSession(episodeIds[0], DateTime.UtcNow.AddHours(-1));
        _bed.AddProviderRecommendation(serieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var title = await _bed.HomeService.GetBecauseYouWatchedTitleAsync(_bed.UserId);
        var result = await _bed.HomeService.GetBecauseYouWatchedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        title.Should().Be("Serie");
        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldKeepVideoSeeds_WhenMusicWasPlayedSince()
    {
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddDays(-1));
        var (_, trackIds) = _bed.AddAlbum("Album", tracks: 30);
        for (var i = 0; i < trackIds.Count; i++)
            _bed.AddCompletedSession(trackIds[i], DateTime.UtcNow.AddMinutes(-i));

        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreSeed_WhenUserRatedItLow()
    {
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-1));
        _bed.AddRating(_seedMovieId, 2);
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task ProviderSource_ShouldRankLikedSeedAboveMoreRecentSeed_WhenUserRatedItHigh()
    {
        var recentSeedId = _bed.AddMovie("Recent seed");
        var otherCandidateId = _bed.AddMovie("Other candidate");

        // Four seeds weigh 4, 3, 2, 1 by recency. The liked boost lifts the second to 4.5.
        _bed.AddCompletedSession(recentSeedId, DateTime.UtcNow.AddHours(-1));
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-2));
        _bed.AddCompletedSession(_bed.AddMovie("Filler 1"), DateTime.UtcNow.AddHours(-3));
        _bed.AddCompletedSession(_bed.AddMovie("Filler 2"), DateTime.UtcNow.AddHours(-4));
        _bed.AddRating(_seedMovieId, 10);
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        _bed.AddProviderRecommendation(recentSeedId, otherCandidateId, "ext-other");
        await _bed.SaveAsync();

        var result = await _bed.ProviderSource.GetCandidatesAsync(_bed.UserId);

        result.Select(c => c.MediaId).Should().Equal(_candidateMovieId, otherCandidateId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldLeaveOutTitle_WhenUserAlreadyPlayedIt()
    {
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-1));
        _bed.AddCompletedState(_candidateMovieId);
        _bed.AddProviderRecommendation(_seedMovieId, _candidateMovieId, "ext-candidate");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldLeaveOutTitle_WhenItHasNoFile()
    {
        var missingId = _bed.AddMovie("Missing", playable: false);
        _bed.AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-1));
        _bed.AddProviderRecommendation(_seedMovieId, missingId, "ext-missing");
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetRecommendedMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetBecauseYouLikeMediaIdsAsync_ShouldReturnUnplayedTitlesOfSignatureGenre()
    {
        string[] western = ["Western"];
        for (var i = 0; i < 3; i++)
            _bed.AddCompletedState(_bed.AddMovie($"Watched western {i}", western));
        var unseenWesternId = _bed.AddMovie("Unseen western", western);
        _bed.AddMovie("Unseen comedy", ["Comedy"]);
        await _bed.SaveAsync();

        var genre = await _bed.HomeService.GetBecauseYouLikeGenreAsync(_bed.UserId);
        var result = await _bed.HomeService.GetBecauseYouLikeMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        genre.Should().Be("Western");
        result.Should().Equal(unseenWesternId);
    }

    [Test]
    public async Task GetBecauseYouLikeGenreAsync_ShouldReturnNull_WhenTooFewTitlesSupportAGenre()
    {
        _bed.AddCompletedState(_bed.AddMovie("Watched western", ["Western"]));
        await _bed.SaveAsync();

        var genre = await _bed.HomeService.GetBecauseYouLikeGenreAsync(_bed.UserId);

        genre.Should().BeNull();
    }
}
