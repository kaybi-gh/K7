using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Entities.Users;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

[TestFixture]
public class RetrospectiveBuilderTests
{
    private RetrospectiveTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new RetrospectiveTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task BuildAsync_ShouldReturnEmptyRetrospective_WhenNothingWasPlayed()
    {
        var dto = await _bed.BuildYearAsync(2025);

        dto.IsEmpty.Should().BeTrue();
        dto.Year.Should().Be(2025);
        dto.Music.Should().BeNull();
        dto.Video.Should().BeNull();
    }

    [Test]
    public async Task BuildAsync_ShouldOnlyCountCompletedPlaysOfThePeriod()
    {
        var track = _bed.AddTrack("Song");
        _bed.AddPlay(track, new DateTime(2025, 3, 1, 10, 0, 0));
        _bed.AddPlay(track, new DateTime(2025, 3, 2, 10, 0, 0), completed: false);
        _bed.AddPlay(track, new DateTime(2024, 12, 31, 10, 0, 0));
        _bed.AddPlay(track, new DateTime(2026, 1, 1, 10, 0, 0));

        var dto = await _bed.BuildYearAsync(2025);

        dto.TotalPlays.Should().Be(1);
        dto.Music!.Plays.Should().Be(1);
    }

    [Test]
    public async Task BuildAsync_ShouldReadTheYearInTheOwnerTimeZone()
    {
        var track = _bed.AddTrack("Song");
        // 23:30 UTC on December 31 is already January 1 in Paris.
        _bed.AddPlay(track, new DateTime(2024, 12, 31, 23, 30, 0));

        var utc = await _bed.BuildYearAsync(2025);
        var paris = await _bed.BuildYearAsync(2025, "Europe/Paris");

        utc.TotalPlays.Should().Be(0);
        paris.TotalPlays.Should().Be(1);
        paris.PlaysByHour[0].Should().Be(1);
        paris.BusiestDay!.Date.Should().Be(new DateOnly(2025, 1, 1));
    }

    [Test]
    public async Task BuildAsync_ShouldCountAResumedPlayOnce_WhenItSpansTwoSessions()
    {
        var track = _bed.AddTrack("Song");
        var reference = _bed.AddPlay(track, new DateTime(2025, 3, 1, 10, 0, 0), seconds: 100);
        _bed.AddPlay(track, new DateTime(2025, 3, 1, 18, 0, 0), seconds: 80, referenceId: reference);

        var dto = await _bed.BuildYearAsync(2025);

        dto.TotalPlays.Should().Be(1);
        dto.TotalHours.Should().Be(Math.Round(180 / 3600.0, 1));
        dto.Music!.TopTracks.Single().PlayCount.Should().Be(1);
    }

    [Test]
    public async Task BuildAsync_ShouldRankTracksArtistsAndAlbums()
    {
        var favorite = _bed.AddTrack("Favorite", artist: "Band", album: "First");
        var other = _bed.AddTrack("Other", artist: "Band", album: "First");
        var rare = _bed.AddTrack("Rare", artist: "Singer", album: "Second");
        foreach (var day in Enumerable.Range(1, 3))
            _bed.AddPlay(favorite, new DateTime(2025, 5, day, 10, 0, 0));
        _bed.AddPlay(other, new DateTime(2025, 5, 4, 10, 0, 0));
        _bed.AddPlay(rare, new DateTime(2025, 5, 5, 10, 0, 0));

        var music = (await _bed.BuildYearAsync(2025)).Music!;

        music.TopTracks[0].Name.Should().Be("Favorite");
        music.TopTracks[0].Subtitle.Should().Be("Band");
        music.TopTracks[0].PlayCount.Should().Be(3);
        music.TopArtists.Select(a => a.Name).Should().Equal("Band", "Singer");
        music.TopArtists[0].PlayCount.Should().Be(4);
        music.TopAlbums[0].Name.Should().Be("First");
        music.UniqueTracks.Should().Be(3);
        music.UniqueArtists.Should().Be(2);
    }

    [Test]
    public async Task BuildAsync_ShouldCountDiscoveries_WhenATrackWasNeverFinishedBefore()
    {
        var known = _bed.AddTrack("Known");
        var discovered = _bed.AddTrack("Discovered");
        _bed.AddPlay(known, new DateTime(2024, 6, 1, 10, 0, 0));
        _bed.AddPlay(known, new DateTime(2025, 6, 1, 10, 0, 0));
        _bed.AddPlay(discovered, new DateTime(2025, 6, 2, 10, 0, 0));

        var music = (await _bed.BuildYearAsync(2025)).Music!;

        music.DiscoveredTracks.Should().Be(1);
    }

    [Test]
    public async Task BuildAsync_ShouldFindStreakBusiestDayAndRepeat()
    {
        var track = _bed.AddTrack("Song");
        // Three days in a row, then a gap, then one day.
        _bed.AddPlay(track, new DateTime(2025, 2, 1, 10, 0, 0));
        _bed.AddPlay(track, new DateTime(2025, 2, 2, 10, 0, 0));
        foreach (var hour in new[] { 8, 9, 10, 11 })
            _bed.AddPlay(track, new DateTime(2025, 2, 3, hour, 0, 0));
        _bed.AddPlay(track, new DateTime(2025, 2, 10, 10, 0, 0));

        var dto = await _bed.BuildYearAsync(2025);

        dto.ActiveDays.Should().Be(4);
        dto.LongestStreakDays.Should().Be(3);
        dto.BusiestDay!.Date.Should().Be(new DateOnly(2025, 2, 3));
        dto.Music!.MostRepeated!.PlayCount.Should().Be(4);
        dto.Music.MostRepeated.Date.Should().Be(new DateOnly(2025, 2, 3));
        dto.Months.Single().TopTrack!.Name.Should().Be("Song");
        // February 3 and 10, 2025 are Mondays: the first of the seven values.
        dto.PlaysByDayOfWeek[0].Should().Be(5);
    }

    [Test]
    public async Task BuildAsync_ShouldTellVideoApart_WithBingeAndSharedWatching()
    {
        var movie = _bed.AddMovie("Film", year: 1999);
        var episodes = _bed.AddSerie("Show", episodes: 4);
        _bed.AddPlay(movie, new DateTime(2025, 4, 1, 20, 0, 0), seconds: 7200, coWatchingWith: "friend");
        foreach (var (episode, index) in episodes.Select((e, i) => (e, i)))
            _bed.AddPlay(episode, new DateTime(2025, 4, 5, 14 + index, 0, 0), seconds: 2400);

        var video = (await _bed.BuildYearAsync(2025)).Video!;

        video.Movies.Should().Be(1);
        video.Episodes.Should().Be(4);
        video.Series.Should().Be(1);
        video.TopMovies.Single().Name.Should().Be("Film");
        video.TopSeries.Single().Name.Should().Be("Show");
        video.TopSeries.Single().PlayCount.Should().Be(4);
        video.BiggestBinge!.Episodes.Should().Be(4);
        video.BiggestBinge.Serie.Name.Should().Be("Show");
        video.SharedPercent.Should().Be(20);
        video.AverageReleaseYear.Should().Be(1999);
    }

    [Test]
    public async Task BuildAsync_ShouldCountWhatTheUserWatchedAsACoViewer()
    {
        var host = _bed.AddUser("host");
        var movie = _bed.AddMovie("Film");
        var reference = _bed.AddPlay(movie, new DateTime(2025, 4, 1, 20, 0, 0), userId: host);
        _bed.Context.MediaPlaybackSessionCoViewers.Add(new MediaPlaybackSessionCoViewer { ReferenceId = reference, UserId = _bed.UserId });
        await _bed.Context.SaveChangesAsync();

        var video = (await _bed.BuildYearAsync(2025)).Video!;

        video.Movies.Should().Be(1);
        video.SharedPercent.Should().Be(100);
    }

    [Test]
    public async Task BuildAsync_ShouldRankTheUserOnTheServer_OnlyWithEnoughOtherUsers()
    {
        var track = _bed.AddTrack("Song");
        _bed.AddPlay(track, new DateTime(2025, 3, 1, 10, 0, 0), seconds: 1000);
        foreach (var index in Enumerable.Range(0, 3))
            _bed.AddPlay(track, new DateTime(2025, 3, 2, 10, 0, 0), seconds: 100, userId: _bed.AddUser($"other{index}"));

        (await _bed.BuildYearAsync(2025)).ServerRank.Should().BeNull();

        _bed.AddPlay(track, new DateTime(2025, 3, 2, 10, 0, 0), seconds: 5000, userId: _bed.AddUser("heavy"));

        // Another time zone id: the first result is cached.
        var ranked = await _bed.BuildYearAsync(2025, "Etc/UTC");
        ranked.ServerRank!.Percentile.Should().Be(75);
    }

    [Test]
    public async Task ForViewer_ShouldNameTheOwnerAndDropIdsAndRank()
    {
        var track = _bed.AddTrack("Song");
        _bed.AddPlay(track, new DateTime(2025, 3, 1, 10, 0, 0));
        var own = await _bed.BuildYearAsync(2025);

        var shared = own.ForViewer("owner", keepImages: false);

        own.Music!.TopTracks.Single().Id.Should().Be(track);
        shared.OwnerDisplayName.Should().Be("owner");
        shared.ServerRank.Should().BeNull();
        RetrospectiveItems.Enumerate(shared).Should().OnlyContain(i => i.Id == null && i.ImageUrl == null);
        shared.TotalPlays.Should().Be(own.TotalPlays);
    }
}
