using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Stats.Queries.GetWatchStats;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Stats.Queries;

[TestFixture]
public class GetWatchStatsQueryHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUser _currentUser = null!;
    private GetWatchStatsQueryHandler _handler = null!;
    private Guid _userId;
    private Guid _movieId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();

        _userId = Guid.NewGuid();
        _movieId = Guid.NewGuid();
        _context.Users.Add(new User { Id = _userId, IdentityUserId = "ident", DisplayName = "viewer" });
        _context.Medias.Add(new Movie { Id = _movieId, Title = "Film" });
        _context.SaveChanges();

        _currentUser = Substitute.For<IUser>();
        _currentUser.Id.Returns(_userId);
        _currentUser.GetSharedProfileIdAsync(Arg.Any<CancellationToken>()).Returns((Guid?)null);

        _handler = new GetWatchStatsQueryHandler(_context, _currentUser);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldIgnoreSessionsWithoutCompletedAt()
    {
        var incompleteReferenceId = Guid.NewGuid();
        var completedReferenceId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        _context.MediaPlaybackSessions.AddRange(
            new MediaPlaybackSession
            {
                Id = Guid.NewGuid(),
                UserId = _userId,
                MediaId = _movieId,
                SessionId = Guid.NewGuid(),
                ReferenceId = incompleteReferenceId,
                StartedAt = now.AddMinutes(-10),
                StoppedAt = now.AddMinutes(-9),
                DurationSeconds = 7200,
                WatchedDurationSeconds = 5,
                State = PlaybackState.Ended
            },
            new MediaPlaybackSession
            {
                Id = Guid.NewGuid(),
                UserId = _userId,
                MediaId = _movieId,
                SessionId = Guid.NewGuid(),
                ReferenceId = completedReferenceId,
                StartedAt = now.AddMinutes(-5),
                CompletedAt = now.AddMinutes(-1),
                DurationSeconds = 7200,
                WatchedDurationSeconds = 6500,
                State = PlaybackState.Ended
            });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(1);
        result.UniqueItemsPlayed.Should().Be(1);
        result.TotalWatchTimeHours.Should().Be(Math.Round(6500 / 3600.0, 1));
        result.TopItems.Should().ContainSingle(i => i.Id == _movieId && i.PlayCount == 1);
    }

    [Test]
    public async Task Handle_ShouldCountAnEpisodeForTheGenresOfItsSerie()
    {
        var (serieId, episodeIds) = AddSerie("Show", episodes: 2);
        AddTag(serieId, MetadataTagKind.Genre, "Drama");
        AddTag(_movieId, MetadataTagKind.Genre, "Heist");
        foreach (var episodeId in episodeIds)
            AddCompletedSession(episodeId, 2400);
        AddCompletedSession(_movieId, 6000);
        await _context.SaveChangesAsync();

        var all = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);
        var episodesOnly = await _handler.Handle(new GetWatchStatsQuery(MediaType.SerieEpisode, "all"), CancellationToken.None);

        all.TopGenres.Select(g => (g.Genre, g.PlayCount)).Should().Equal(("Drama", 2), ("Heist", 1));
        episodesOnly.TopGenres.Select(g => (g.Genre, g.PlayCount)).Should().Equal(("Drama", 2));
    }

    [Test]
    public async Task Handle_ShouldRankDirectorsOnTitles_ThenOnWatchTime()
    {
        var filmDirector = AddPerson("Film director");
        var showCreator = AddPerson("Show creator");
        var secondMovieId = AddMovie("Second film");
        var (serieId, episodeIds) = AddSerie("Show", episodes: 5);
        AddCrew(_movieId, filmDirector, "Director");
        AddCrew(secondMovieId, filmDirector, "Director");
        AddCrew(serieId, showCreator, "Creator");
        AddCrew(serieId, AddPerson("Writer"), "Writer");
        AddCompletedSession(_movieId, 3600);
        AddCompletedSession(secondMovieId, 3600);
        foreach (var episodeId in episodeIds)
            AddCompletedSession(episodeId, 3600);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        // Five hours of one serie stay one title: two movies of one director come first.
        result.TopDirectors.Select(d => (d.Name, d.TitleCount, d.WatchTimeHours))
            .Should().Equal(("Film director", 2, 2), ("Show creator", 1, 5));
        result.TopDirectors[0].Id.Should().Be(filmDirector);
    }

    [Test]
    public async Task Handle_ShouldRankActorsOfTheFirstRoles_StudiosNetworksAndDecades()
    {
        var lead = AddPerson("Lead");
        var extra = AddPerson("Extra");
        var (serieId, episodeIds) = AddSerie("Show", episodes: 1, year: 2014);
        _context.Medias.OfType<Movie>().Single(m => m.Id == _movieId).ReleaseDate = new DateOnly(1995, 6, 1);
        AddActor(_movieId, lead, order: 0);
        AddActor(serieId, lead, order: 3);
        AddActor(_movieId, extra, order: 20);
        AddTag(_movieId, MetadataTagKind.Studio, "A24");
        AddTag(serieId, MetadataTagKind.Network, "HBO");
        AddCompletedSession(_movieId, 7200);
        AddCompletedSession(episodeIds[0], 1800);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TopActors.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Name = "Lead", TitleCount = 2, WatchTimeHours = 2.5 });
        result.TopStudios.Select(s => s.Name).Should().Equal("A24");
        result.TopNetworks.Select(s => s.Name).Should().Equal("HBO");
        result.TopDecades.Select(d => (d.Name, d.Id)).Should().Equal(("1990", (Guid?)null), ("2010", null));
    }

    [Test]
    public async Task Handle_ShouldLeaveMusicOutOfTheCreditRankings()
    {
        var trackId = Guid.NewGuid();
        var albumId = Guid.NewGuid();
        _context.Medias.Add(new MusicAlbum { Id = albumId, Title = "Album" });
        _context.Medias.Add(new MusicTrack { Id = trackId, AlbumId = albumId, Title = "Track", TrackNumber = 1, ReleaseDate = new DateOnly(1984, 1, 1) });
        AddTag(trackId, MetadataTagKind.Studio, "Label");
        AddCompletedSession(trackId, 200);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(1);
        result.TopStudios.Should().BeEmpty();
        result.TopDecades.Should().BeEmpty();
        result.TopDirectors.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldReturnEmpty_WhenOnlyIncompleteSessionsExist()
    {
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _movieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = DateTime.UtcNow.AddMinutes(-2),
            StoppedAt = DateTime.UtcNow.AddMinutes(-1),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 5,
            State = PlaybackState.Ended
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(0);
        result.UniqueItemsPlayed.Should().Be(0);
        result.TotalWatchTimeHours.Should().Be(0);
        result.TopItems.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldIncludeSharedProfileSessions_InPersonalStats()
    {
        var sharedProfileId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        _context.SharedProfiles.Add(new SharedProfile
        {
            Id = sharedProfileId,
            Name = "Couple",
            HostUserId = _userId,
            CreatedByUserId = _userId
        });
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _movieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            SharedProfileId = sharedProfileId,
            StartedAt = now.AddMinutes(-10),
            CompletedAt = now.AddMinutes(-2),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 6000,
            State = PlaybackState.Ended
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(1);
        result.UniqueItemsPlayed.Should().Be(1);
        result.TopItems.Should().ContainSingle(i => i.Id == _movieId && i.PlayCount == 1);
    }

    [Test]
    public async Task Handle_ShouldIncludeSharedProfileSessions_WhenCoViewer()
    {
        var sharedProfileId = Guid.NewGuid();
        var actorUserId = Guid.NewGuid();
        var referenceId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        _context.Users.Add(new User { Id = actorUserId, DisplayName = "actor" });
        _context.SharedProfiles.Add(new SharedProfile
        {
            Id = sharedProfileId,
            Name = "Couple",
            HostUserId = actorUserId,
            CreatedByUserId = actorUserId
        });
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = actorUserId,
            MediaId = _movieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = referenceId,
            SharedProfileId = sharedProfileId,
            StartedAt = now.AddMinutes(-10),
            CompletedAt = now.AddMinutes(-2),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 6000,
            State = PlaybackState.Ended
        });
        _context.MediaPlaybackSessionCoViewers.Add(new MediaPlaybackSessionCoViewer
        {
            ReferenceId = referenceId,
            UserId = _userId
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(1);
        result.UniqueItemsPlayed.Should().Be(1);
        result.TopItems.Should().ContainSingle(i => i.Id == _movieId && i.PlayCount == 1);
        result.TotalWatchTimeHours.Should().Be(Math.Round(6000 / 3600.0, 1));
    }

    [Test]
    public async Task Handle_ShouldScopeToSharedProfileOnly_WhenSharedProfileActive()
    {
        var sharedProfileId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        _context.Users.Add(new User { Id = otherUserId, DisplayName = "other" });
        _context.SharedProfiles.Add(new SharedProfile
        {
            Id = sharedProfileId,
            Name = "Couple",
            HostUserId = _userId,
            CreatedByUserId = _userId
        });
        _context.MediaPlaybackSessions.AddRange(
            new MediaPlaybackSession
            {
                Id = Guid.NewGuid(),
                UserId = _userId,
                MediaId = _movieId,
                SessionId = Guid.NewGuid(),
                ReferenceId = Guid.NewGuid(),
                SharedProfileId = sharedProfileId,
                StartedAt = now.AddMinutes(-10),
                CompletedAt = now.AddMinutes(-2),
                DurationSeconds = 7200,
                WatchedDurationSeconds = 6000,
                State = PlaybackState.Ended
            },
            new MediaPlaybackSession
            {
                Id = Guid.NewGuid(),
                UserId = _userId,
                MediaId = _movieId,
                SessionId = Guid.NewGuid(),
                ReferenceId = Guid.NewGuid(),
                SharedProfileId = null,
                StartedAt = now.AddMinutes(-20),
                CompletedAt = now.AddMinutes(-15),
                DurationSeconds = 7200,
                WatchedDurationSeconds = 5000,
                State = PlaybackState.Ended
            });
        await _context.SaveChangesAsync();

        _currentUser.GetSharedProfileIdAsync(Arg.Any<CancellationToken>()).Returns(sharedProfileId);

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.TotalPlays.Should().Be(1);
        result.TotalWatchTimeHours.Should().Be(Math.Round(6000 / 3600.0, 1));
    }

    [Test]
    public async Task Handle_ShouldCompareTheTimeWithThePeriodBefore_AndOnlyWithIt()
    {
        AddSession(_movieId, 1800, DateTime.UtcNow.AddDays(-1));
        AddSession(_movieId, 1200, DateTime.UtcNow.AddDays(-9));
        AddSession(_movieId, 6000, DateTime.UtcNow.AddDays(-40));
        await _context.SaveChangesAsync();

        var week = await _handler.Handle(new GetWatchStatsQuery(Period: "week"), CancellationToken.None);
        var all = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        week.TotalWatchTimeMinutes.Should().Be(30);
        week.PreviousWatchTimeMinutes.Should().Be(20);
        week.PlaysOverTime.Sum(p => p.WatchTimeMinutes).Should().BeApproximately(30, 0.1);
        all.PreviousWatchTimeMinutes.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldLeaveOutTheComparison_WhenNothingWasPlayedBefore()
    {
        AddSession(_movieId, 1800, DateTime.UtcNow.AddDays(-1));
        await _context.SaveChangesAsync();

        var week = await _handler.Handle(new GetWatchStatsQuery(Period: "week"), CancellationToken.None);

        week.PreviousWatchTimeMinutes.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldReadTheHoursInTheTimeZoneOfTheReader()
    {
        AddSession(_movieId, 1800, new DateTime(2026, 1, 10, 23, 30, 0, DateTimeKind.Utc));
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all", TimeZoneId: "Asia/Tokyo"), CancellationToken.None);

        result.PlaysByHourOfDay.Single(h => h.Count > 0).Hour.Should().Be(8);
        result.PlaysOverTime.Single(p => p.Count > 0).Date.Date.Should().Be(new DateTime(2026, 1, 11));
    }

    [Test]
    public async Task Handle_ShouldCountTheShows_AndThePlaysOfEachType()
    {
        var (_, episodeIds) = AddSerie("Show", episodes: 2);
        foreach (var episodeId in episodeIds)
            AddCompletedSession(episodeId, 1200);
        AddCompletedSession(_movieId, 1200);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetWatchStatsQuery(Period: "all"), CancellationToken.None);

        result.UniqueShowsPlayed.Should().Be(1);
        result.UniqueArtistsPlayed.Should().Be(0);
        result.PlaysByMediaType.Select(t => (t.MediaType, t.PlayCount)).Should().Equal(("SerieEpisode", 2), ("Movie", 1));
        result.TopUsers.Should().BeEmpty();
    }

    private Guid AddMovie(string title)
    {
        var id = Guid.NewGuid();
        _context.Medias.Add(new Movie { Id = id, Title = title });
        return id;
    }

    private (Guid SerieId, List<Guid> EpisodeIds) AddSerie(string title, int episodes, int? year = null)
    {
        var serieId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        _context.Medias.Add(new Serie { Id = serieId, Title = title, ReleaseDate = year is { } y ? new DateOnly(y, 1, 1) : null });
        _context.Medias.Add(new SerieSeason { Id = seasonId, SerieId = serieId, Title = "Season 1", SeasonNumber = 1 });

        var episodeIds = new List<Guid>();
        for (var i = 1; i <= episodes; i++)
        {
            var episodeId = Guid.NewGuid();
            _context.Medias.Add(new SerieEpisode { Id = episodeId, SerieId = serieId, SeasonId = seasonId, Title = $"Episode {i}", EpisodeNumber = i });
            episodeIds.Add(episodeId);
        }

        return (serieId, episodeIds);
    }

    private Guid AddPerson(string name)
    {
        var id = Guid.NewGuid();
        _context.Persons.Add(new Person { Id = id, Name = name });
        return id;
    }

    private void AddCrew(Guid mediaId, Guid personId, string job) =>
        _context.PersonRoles.Add(new CrewMember { Id = Guid.NewGuid(), MediaId = mediaId, PersonId = personId, Department = "Crew", Job = job });

    private void AddActor(Guid mediaId, Guid personId, int order) =>
        _context.PersonRoles.Add(new Actor { Id = Guid.NewGuid(), MediaId = mediaId, PersonId = personId, Order = order, CharacterName = "Character" });

    private void AddTag(Guid mediaId, MetadataTagKind kind, string name)
    {
        var tag = new MetadataTag { Id = Guid.NewGuid(), Kind = kind, NormalizedKey = name.ToLowerInvariant(), DisplayName = name };
        _context.MetadataTags.Add(tag);
        _context.MediaMetadataTags.Add(new MediaMetadataTag { MediaId = mediaId, MetadataTagId = tag.Id });
    }

    private void AddCompletedSession(Guid mediaId, double watchedSeconds) =>
        AddSession(mediaId, watchedSeconds, DateTime.UtcNow.AddMinutes(-1));

    private void AddSession(Guid mediaId, double watchedSeconds, DateTime completedAt) =>
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = mediaId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = completedAt.AddSeconds(-watchedSeconds),
            CompletedAt = completedAt,
            DurationSeconds = watchedSeconds,
            WatchedDurationSeconds = watchedSeconds,
            State = PlaybackState.Ended
        });
}
