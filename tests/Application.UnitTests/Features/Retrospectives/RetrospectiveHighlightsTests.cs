using K7.Server.Application.Features.Retrospectives.Services;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

[TestFixture]
public class RetrospectiveHighlightsTests
{
    private RetrospectiveTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new RetrospectiveTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Reviews_ShouldCountWhatWasRatedAndReviewedOverThePeriod()
    {
        var loved = _bed.AddMovie("Loved");
        var alsoLoved = _bed.AddMovie("Also loved");
        var hated = _bed.AddMovie("Hated");
        var before = _bed.AddMovie("Rated before");
        _bed.AddPlay(loved, At(3, 1));
        _bed.AddRating(loved, 10, At(3, 2));
        _bed.AddRating(alsoLoved, 10, At(4, 2));
        _bed.AddRating(hated, 1, At(5, 2));
        _bed.AddRating(before, 6, new DateTime(2024, 5, 2));
        _bed.AddReview(loved, At(3, 3));
        _bed.AddReview(before, new DateTime(2024, 5, 3));

        var reviews = (await _bed.BuildYearAsync(2025)).Reviews!;

        reviews.Ratings.Should().Be(3);
        reviews.Reviews.Should().Be(1);
        reviews.AverageStars.Should().Be(3.5);
        reviews.Highest!.Stars.Should().Be(5);
        reviews.Highest.Count.Should().Be(2);
        reviews.Highest.Items.Select(i => i.Name).Should().Equal("Also loved", "Loved");
        reviews.Lowest!.Stars.Should().Be(0.5);
        reviews.Lowest.Items.Select(i => i.Name).Should().Equal("Hated");
    }

    [Test]
    public async Task Reviews_ShouldBeNull_WhenNothingWasRatedNorReviewed()
    {
        _bed.AddPlay(_bed.AddMovie("Movie"), At(3, 1));

        var dto = await _bed.BuildYearAsync(2025);

        dto.Reviews.Should().BeNull();
        dto.Distinctions.Should().BeEmpty();
    }

    [Test]
    public async Task Reviews_ShouldNameNoExtreme_WhenEveryRatingIsMiddling()
    {
        var movie = _bed.AddMovie("Fine");
        _bed.AddPlay(movie, At(3, 1));
        _bed.AddRating(movie, 6, At(3, 2));

        var reviews = (await _bed.BuildYearAsync(2025)).Reviews!;

        reviews.Highest.Should().BeNull();
        reviews.Lowest.Should().BeNull();
    }

    [Test]
    public void ResolveDistinctions_ShouldFollowTheCountsAndTheAverage()
    {
        RetrospectiveHighlightsBuilder.ResolveDistinctions(null).Should().BeEmpty();
        RetrospectiveHighlightsBuilder.ResolveDistinctions(new RetrospectiveReviewsDto { Ratings = 9, Reviews = 9, AverageStars = 1 })
            .Should().BeEmpty();
        RetrospectiveHighlightsBuilder.ResolveDistinctions(new RetrospectiveReviewsDto { Ratings = 30, Reviews = 10, AverageStars = 2.5 })
            .Should().Equal(RetrospectiveDistinction.Critic, RetrospectiveDistinction.ToughJudge, RetrospectiveDistinction.Rater);
        RetrospectiveHighlightsBuilder.ResolveDistinctions(new RetrospectiveReviewsDto { Ratings = 10, AverageStars = 4.5 })
            .Should().Equal(RetrospectiveDistinction.Generous);
    }

    [Test]
    public async Task Facts_ShouldOnlyTellHowThePeriodStarted_WhenNothingStandsOut()
    {
        var track = _bed.AddTrack("Song");
        _bed.AddPlay(track, At(3, 1));
        _bed.AddPlay(_bed.AddMovie("Movie"), At(4, 1));

        var facts = (await _bed.BuildYearAsync(2025)).Facts;

        var bookends = facts.Should().ContainSingle().Subject;
        bookends.Kind.Should().Be(RetrospectiveFactKind.Bookends);
        bookends.Item!.Name.Should().Be("Song");
        bookends.Date.Should().Be(new DateOnly(2025, 3, 1));
        // 2025 is over for the clock of the bed: the last play closes it.
        bookends.OtherItem!.Name.Should().Be("Movie");
    }

    [Test]
    public async Task Bookends_ShouldNotNameALastPlay_WhileThePeriodIsRunning()
    {
        _bed.AddPlay(_bed.AddTrack("Song"), new DateTime(2026, 1, 5, 10, 0, 0));
        _bed.AddPlay(_bed.AddMovie("Movie"), new DateTime(2026, 2, 5, 10, 0, 0));

        var facts = (await _bed.BuildYearAsync(2026)).Facts;

        facts.Single(f => f.Kind == RetrospectiveFactKind.Bookends).OtherItem.Should().BeNull();
    }

    [Test]
    public async Task OnlyOne_ShouldNameWhatNoOtherUserPlayed_OnceEnoughUsersAreActive()
    {
        var mine = _bed.AddMovie("Mine alone");
        var shared = _bed.AddMovie("Everyone's");
        foreach (var movie in new[] { mine, shared })
        {
            _bed.AddPlay(movie, At(3, 1));
            _bed.AddPlay(movie, At(3, 8));
        }

        var others = Enumerable.Range(0, 3).Select(i => _bed.AddUser($"user{i}")).ToList();
        foreach (var other in others)
            _bed.AddPlay(shared, At(4, 1), userId: other);

        (await _bed.BuildYearAsync(2025)).Facts.Should().NotContain(f => f.Kind == RetrospectiveFactKind.OnlyOne);

        _bed.AddPlay(shared, At(4, 1), userId: _bed.AddUser("fourth"));
        var fact = (await _bed.BuildYearAsync(2025, "Europe/Paris")).Facts.Single(f => f.Kind == RetrospectiveFactKind.OnlyOne);

        fact.Item!.Name.Should().Be("Mine alone");
        fact.Value.Should().Be(2);
    }

    [Test]
    public async Task Obsession_ShouldNameAnAlbumPlayedALotInAFewDaysThenLeftAlone()
    {
        var obsession = _bed.AddTrack("Loop", album: "Short love");
        var steady = _bed.AddTrack("Steady", album: "Long love");
        for (var i = 0; i < 15; i++)
        {
            _bed.AddPlay(obsession, At(3, 1 + i % 10));
            _bed.AddPlay(steady, At(1 + i % 12, 20));
        }

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.Obsession);

        fact.Item!.Name.Should().Be("Short love");
        fact.Value.Should().Be(15);
        fact.OtherValue.Should().Be(10);
        fact.Date.Should().Be(new DateOnly(2025, 3, 1));
    }

    [Test]
    public async Task NewFavorite_ShouldNameATopArtistNeverPlayedBefore()
    {
        var old = _bed.AddTrack("Old song", artist: "Old band", album: "Old");
        var discovery = _bed.AddTrack("New song", artist: "New band", album: "New");
        _bed.AddPlay(old, new DateTime(2024, 6, 1));
        for (var i = 0; i < 12; i++)
        {
            _bed.AddPlay(old, At(2, 1 + i));
            _bed.AddPlay(discovery, At(5, 1 + i));
        }

        _bed.AddPlay(old, At(2, 20));

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.NewFavorite);

        fact.Item!.Name.Should().Be("New band");
        fact.Value.Should().Be(2);
    }

    [Test]
    public async Task NewFavorite_ShouldSayNothing_WhenTheAccountHasNoEarlierHistory()
    {
        var track = _bed.AddTrack("Song");
        for (var i = 0; i < 12; i++)
            _bed.AddPlay(track, At(5, 1 + i));

        (await _bed.BuildYearAsync(2025)).Facts.Should().NotContain(f => f.Kind == RetrospectiveFactKind.NewFavorite);
    }

    [Test]
    public async Task SerieCompleted_ShouldNameASerieWatchedToItsLastEpisode()
    {
        var finished = _bed.AddSerie("Finished", 8);
        var started = _bed.AddSerie("Started", 10);
        for (var i = 0; i < 8; i++)
        {
            _bed.AddPlay(finished[i], At(3, 1 + i));
            _bed.AddPlay(started[i], At(4, 1 + i));
        }

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.SerieCompleted);

        fact.Item!.Name.Should().Be("Finished");
        fact.Value.Should().Be(8);
    }

    [Test]
    public async Task AgainstTheGrain_ShouldNameTheRatingFurthestFromThePublic()
    {
        var panned = _bed.AddMovie("Loved by all but me");
        var agreed = _bed.AddMovie("Agreed");
        _bed.AddPlay(panned, At(3, 1));
        _bed.AddRating(panned, 2, At(3, 2));
        _bed.AddPublicRating(panned, 8.4);
        _bed.AddRating(agreed, 8, At(3, 2));
        _bed.AddPublicRating(agreed, 7.6);

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.AgainstTheGrain);

        fact.Item!.Name.Should().Be("Loved by all but me");
        fact.Value.Should().Be(1);
        fact.OtherValue.Should().Be(4);
    }

    [Test]
    public async Task WeeklyRitual_ShouldNameAnArtistThatComesBackOnTheSameDayOfTheWeek()
    {
        var sundays = _bed.AddTrack("Sunday song", artist: "Sunday band", album: "Sunday");
        var daily = _bed.AddTrack("Daily song", artist: "Daily band", album: "Daily");
        // March 2, 2025 is a Sunday.
        for (var week = 0; week < 8; week++)
            _bed.AddPlay(sundays, new DateTime(2025, 3, 2, 10, 0, 0).AddDays(7 * week));

        for (var day = 0; day < 20; day++)
            _bed.AddPlay(daily, new DateTime(2025, 6, 1, 10, 0, 0).AddDays(day));

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.WeeklyRitual);

        fact.Item!.Name.Should().Be("Sunday band");
        fact.Value.Should().Be(6);
        fact.OtherValue.Should().Be(8);
    }

    [Test]
    public async Task Rewatch_ShouldNameAMovieWatchedThreeTimes()
    {
        var movie = _bed.AddMovie("Again");
        var once = _bed.AddMovie("Once");
        _bed.AddPlay(once, At(1, 1));
        for (var i = 0; i < 3; i++)
            _bed.AddPlay(movie, At(2 + i, 1));

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.Rewatch);

        fact.Item!.Name.Should().Be("Again");
        fact.Value.Should().Be(3);
    }

    [Test]
    public async Task TimeTravel_ShouldNameTheOldestAndTheNewestTitles_WhenDecadesApart()
    {
        _bed.AddPlay(_bed.AddMovie("Old movie", year: 1957), At(2, 1));
        _bed.AddPlay(_bed.AddTrack("New song", album: "New album", year: 2025), At(3, 1));
        _bed.AddPlay(_bed.AddMovie("Undated"), At(4, 1));

        var fact = (await _bed.BuildYearAsync(2025)).Facts.Single(f => f.Kind == RetrospectiveFactKind.TimeTravel);

        fact.Item!.Name.Should().Be("Old movie");
        fact.Value.Should().Be(1957);
        fact.OtherItem!.Name.Should().Be("New song");
        fact.OtherValue.Should().Be(2025);
    }

    [Test]
    public async Task Faithful_ShouldNameAnArtistPlayedNearlyEveryMonth_AndFactsComeRarestFirst()
    {
        var tracks = Enumerable.Range(0, 40).Select(i => _bed.AddTrack($"Song {i}", artist: "Band", album: "Album")).ToList();
        for (var i = 0; i < tracks.Count; i++)
            _bed.AddPlay(tracks[i], At(1 + i % 10, 1 + i % 5));

        var facts = (await _bed.BuildYearAsync(2025)).Facts;

        var faithful = facts.Single(f => f.Kind == RetrospectiveFactKind.Faithful);
        faithful.Item!.Name.Should().Be("Band");
        faithful.Value.Should().Be(10);
        // The same artist qualifies for the discography: the reader keeps the first of the two.
        facts.Select(f => f.Kind).Should().Equal(
            RetrospectiveFactKind.Faithful, RetrospectiveFactKind.Discography, RetrospectiveFactKind.Bookends);
    }

    [Test]
    public async Task Discography_ShouldNameAnArtistOfWhomManyTracksWerePlayed()
    {
        var tracks = Enumerable.Range(0, 40).Select(i => _bed.AddTrack($"Song {i}", artist: "Band", album: "Album")).ToList();
        foreach (var track in tracks)
            _bed.AddPlay(track, At(3, 1));

        var facts = (await _bed.BuildYearAsync(2025)).Facts;

        var fact = facts.Single(f => f.Kind == RetrospectiveFactKind.Discography);
        fact.Item!.Name.Should().Be("Band");
        fact.Value.Should().Be(40);
        facts.Should().NotContain(f => f.Kind == RetrospectiveFactKind.Faithful);
    }

    [Test]
    public async Task ForViewer_ShouldKeepRatingsReviewsAndServerComparisonsWithTheOwner()
    {
        var movie = _bed.AddMovie("Mine alone");
        _bed.AddPlay(movie, At(3, 1));
        _bed.AddPlay(movie, At(3, 8));
        _bed.AddPlay(movie, At(3, 15));
        _bed.AddRating(movie, 2, At(3, 16));
        _bed.AddPublicRating(movie, 9);
        var elsewhere = _bed.AddMovie("Elsewhere");
        for (var i = 0; i < 4; i++)
            _bed.AddPlay(elsewhere, At(4, 1), userId: _bed.AddUser($"user{i}"));

        var own = await _bed.BuildYearAsync(2025);
        var shared = own.ForViewer("owner", keepImages: true);

        own.Reviews.Should().NotBeNull();
        own.Facts.Select(f => f.Kind).Should().Contain(RetrospectiveFactKind.OnlyOne);
        shared.Reviews.Should().BeNull();
        shared.Distinctions.Should().BeEmpty();
        shared.Facts.Select(f => f.Kind).Should()
            .NotContain([RetrospectiveFactKind.OnlyOne, RetrospectiveFactKind.AgainstTheGrain])
            .And.Contain(RetrospectiveFactKind.Bookends);
        RetrospectiveItems.Enumerate(shared).Should().OnlyContain(i => i.Id == null);
    }

    private static DateTime At(int month, int day) => new(2025, month, day, 10, 0, 0);
}
