namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class ServerActivityRecommendationSourceTests
{
    private RecommendationTestBed _bed = null!;
    private Guid _sharedMovieId;
    private Guid _otherMovieId;

    [SetUp]
    public void SetUp()
    {
        _bed = new RecommendationTestBed();
        _sharedMovieId = _bed.AddMovie("Watched by everyone");
        _otherMovieId = _bed.AddMovie("Watched by the others");
        _bed.AddCompletedSession(_sharedMovieId, DateTime.UtcNow.AddHours(-1));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetCandidatesAsync_ShouldProposeWhatSimilarUsersFinished()
    {
        AddUserWhoFinished(_sharedMovieId, _otherMovieId);
        AddUserWhoFinished(_sharedMovieId, _otherMovieId);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetCandidatesAsync(_bed.UserId);

        result.Select(c => c.MediaId).Should().Equal(_otherMovieId);
    }

    [Test]
    public async Task GetCandidatesAsync_ShouldProposeSerie_WhenSimilarUsersFinishedOneOfItsEpisodes()
    {
        var (serieId, episodeIds) = _bed.AddSerie("Serie", episodes: 2);
        AddUserWhoFinished(_sharedMovieId, episodeIds[0]);
        AddUserWhoFinished(_sharedMovieId, episodeIds[1]);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetCandidatesAsync(_bed.UserId);

        result.Select(c => c.MediaId).Should().Equal(serieId);
    }

    [Test]
    public async Task GetCandidatesAsync_ShouldReturnNothing_WhenASingleOtherUserFinishedTheTitle()
    {
        AddUserWhoFinished(_sharedMovieId, _otherMovieId);
        AddUserWhoFinished(_sharedMovieId);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetCandidatesAsync(_bed.UserId);

        // One person alone must not be readable through someone else's recommendations.
        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetCandidatesAsync_ShouldIgnoreUsers_WhoHaveNothingInCommon()
    {
        var unrelatedMovieId = _bed.AddMovie("Unrelated");
        AddUserWhoFinished(unrelatedMovieId, _otherMovieId);
        AddUserWhoFinished(unrelatedMovieId, _otherMovieId);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetCandidatesAsync(_bed.UserId);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetCandidatesAsync_ShouldIgnoreUser_WhoOptedOut()
    {
        AddUserWhoFinished(_sharedMovieId, _otherMovieId);
        var optedOutId = _bed.AddOtherUser(contributesToServerActivity: false);
        _bed.AddCompletedState(_sharedMovieId, userId: optedOutId);
        _bed.AddCompletedState(_otherMovieId, userId: optedOutId);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetCandidatesAsync(_bed.UserId);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetPopularMediaIdsAsync_ShouldRankByNumberOfUsers()
    {
        var first = _bed.AddOtherUser();
        var second = _bed.AddOtherUser();
        _bed.AddCompletedSession(_sharedMovieId, DateTime.UtcNow.AddDays(-2), first);
        _bed.AddCompletedSession(_sharedMovieId, DateTime.UtcNow.AddDays(-3), second);
        _bed.AddCompletedSession(_otherMovieId, DateTime.UtcNow.AddDays(-2), first);
        _bed.AddCompletedSession(_otherMovieId, DateTime.UtcNow.AddDays(-3), second);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetPopularMediaIdsAsync();

        // Three users finished the first movie, two the second.
        result.Should().Equal(_sharedMovieId, _otherMovieId);
    }

    [Test]
    public async Task GetPopularMediaIdsAsync_ShouldLeaveOutTitle_WhenASingleUserPlayedIt()
    {
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetPopularMediaIdsAsync();

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetPopularMediaIdsAsync_ShouldLeaveOutPlays_OlderThanTheWindow()
    {
        var other = _bed.AddOtherUser();
        _bed.AddCompletedSession(_sharedMovieId, DateTime.UtcNow.AddDays(-90), other);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetPopularMediaIdsAsync();

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetPopularMediaIdsAsync_ShouldCountSeveralEpisodesOfOneUserOnce()
    {
        var (serieId, episodeIds) = _bed.AddSerie("Serie", episodes: 3);
        var other = _bed.AddOtherUser();
        foreach (var episodeId in episodeIds)
            _bed.AddCompletedSession(episodeId, DateTime.UtcNow.AddDays(-1), other);
        await _bed.SaveAsync();

        var result = await _bed.ServerActivitySource.GetPopularMediaIdsAsync();

        // One user binge-watching is still one user.
        result.Should().NotContain(serieId);
    }

    [Test]
    public async Task GetPopularOnServerMediaIdsAsync_ShouldKeepTitlesTheUserAlreadyPlayed()
    {
        var other = _bed.AddOtherUser();
        _bed.AddCompletedSession(_sharedMovieId, DateTime.UtcNow.AddDays(-1), other);
        _bed.AddCompletedState(_sharedMovieId);
        await _bed.SaveAsync();

        var result = await _bed.HomeService.GetPopularOnServerMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().Equal(_sharedMovieId);
    }

    private void AddUserWhoFinished(params Guid[] mediaIds)
    {
        var userId = _bed.AddOtherUser();
        foreach (var mediaId in mediaIds)
            _bed.AddCompletedState(mediaId, userId: userId);
    }
}
