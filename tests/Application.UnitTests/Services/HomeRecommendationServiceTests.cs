using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Services;

[TestFixture]
public class HomeRecommendationServiceTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private HomeRecommendationService _service = null!;
    private Guid _userId;
    private Guid _seedMovieId;
    private Guid _candidateMovieId;
    private Guid _libraryId;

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
        _seedMovieId = Guid.NewGuid();
        _candidateMovieId = Guid.NewGuid();
        _libraryId = Guid.NewGuid();
        var libraryId = _libraryId;
        var groupId = Guid.NewGuid();

        _context.Users.Add(new User { Id = _userId, IdentityUserId = "ident", DisplayName = "viewer" });
        _context.LibraryGroups.Add(new LibraryGroup
        {
            Id = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie
        });
        _context.Libraries.Add(new Library
        {
            Id = libraryId,
            LibraryGroupId = groupId,
            MediaType = LibraryMediaType.Movie,
            Title = "Movies",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        _context.Medias.AddRange(
            new Movie { Id = _seedMovieId, Title = "Seed" },
            new Movie { Id = _candidateMovieId, Title = "Candidate" });
        _context.MediaLibraryAvailabilities.AddRange(
            new MediaLibraryAvailability { MediaId = _seedMovieId, LibraryId = libraryId },
            new MediaLibraryAvailability { MediaId = _candidateMovieId, LibraryId = libraryId });
        _context.SaveChanges();

        _service = new HomeRecommendationService(_context, new MediaAccessFilter(_context), Substitute.For<IUser>());
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreIncompleteSessions()
    {
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _seedMovieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            StoppedAt = DateTime.UtcNow.AddMinutes(-4),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 5,
            State = PlaybackState.Ended
        });
        AddRecommendationAndCandidateExternalId();
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldSeedFromCompletedSessions()
    {
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _seedMovieId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = DateTime.UtcNow.AddHours(-2),
            CompletedAt = DateTime.UtcNow.AddHours(-1),
            DurationSeconds = 7200,
            WatchedDurationSeconds = 6500,
            State = PlaybackState.Ended
        });
        AddRecommendationAndCandidateExternalId();
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreIncompleteUserMediaStates()
    {
        _context.UserMediaStates.Add(new UserMediaState
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _seedMovieId,
            LastInteractedAt = DateTime.UtcNow,
            IsCompleted = false,
        });
        AddRecommendationAndCandidateExternalId();
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldSeedFromSerie_WhenEpisodeCompleted()
    {
        var (serieId, episodeId) = AddSerieWithEpisode();
        AddCompletedSession(episodeId, DateTime.UtcNow.AddHours(-1));
        AddRecommendationAndCandidateExternalId(serieId);
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetBecauseYouWatchedMediaIdsAsync_ShouldSeedFromSerie_WhenEpisodeCompleted()
    {
        var (serieId, episodeId) = AddSerieWithEpisode();
        AddCompletedSession(episodeId, DateTime.UtcNow.AddHours(-1));
        AddRecommendationAndCandidateExternalId(serieId);
        await _context.SaveChangesAsync();

        var title = await _service.GetBecauseYouWatchedTitleAsync(_userId);
        var result = await _service.GetBecauseYouWatchedMediaIdsAsync(_userId, null, 1, 20);

        title.Should().Be("Serie");
        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldKeepVideoSeeds_WhenMusicWasPlayedSince()
    {
        AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddDays(-1));
        var albumId = Guid.NewGuid();
        _context.Medias.Add(new MusicAlbum { Id = albumId, Title = "Album" });
        for (var i = 0; i < 30; i++)
        {
            var trackId = Guid.NewGuid();
            _context.Medias.Add(new MusicTrack { Id = trackId, AlbumId = albumId, Title = "Track" });
            AddCompletedSession(trackId, DateTime.UtcNow.AddMinutes(-i));
        }

        AddRecommendationAndCandidateExternalId();
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().Equal(_candidateMovieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldIgnoreSeed_WhenUserRatedItLow()
    {
        AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-1));
        _context.Ratings.Add(new UserRating
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _seedMovieId,
            Value = 2,
            MinimumValue = 0,
            MaximumValue = 10
        });
        AddRecommendationAndCandidateExternalId();
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldRankLikedSeedAboveMoreRecentSeed_WhenUserRatedItHigh()
    {
        var recentSeedId = Guid.NewGuid();
        var otherCandidateId = Guid.NewGuid();
        _context.Medias.AddRange(
            new Movie { Id = recentSeedId, Title = "Recent seed" },
            new Movie { Id = otherCandidateId, Title = "Other candidate" });
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = otherCandidateId, LibraryId = _libraryId });

        // Four seeds weigh 4, 3, 2, 1 by recency. The liked boost lifts the second to 4.5.
        AddCompletedSession(recentSeedId, DateTime.UtcNow.AddHours(-1));
        AddCompletedSession(_seedMovieId, DateTime.UtcNow.AddHours(-2));
        for (var i = 0; i < 2; i++)
        {
            var fillerId = Guid.NewGuid();
            _context.Medias.Add(new Movie { Id = fillerId, Title = "Filler" });
            AddCompletedSession(fillerId, DateTime.UtcNow.AddHours(-3 - i));
        }

        _context.Ratings.Add(new UserRating
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = _seedMovieId,
            Value = 10,
            MinimumValue = 0,
            MaximumValue = 10
        });
        AddRecommendationAndCandidateExternalId();
        AddRecommendationAndCandidateExternalId(recentSeedId, otherCandidateId, "ext-other");
        await _context.SaveChangesAsync();

        var result = await _service.GetRecommendedMediaIdsAsync(_userId, null, 1, 20);

        result.Should().Equal(_candidateMovieId, otherCandidateId);
    }

    private (Guid SerieId, Guid EpisodeId) AddSerieWithEpisode()
    {
        var serieId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var episodeId = Guid.NewGuid();
        _context.Medias.AddRange(
            new Serie { Id = serieId, Title = "Serie" },
            new SerieSeason { Id = seasonId, SerieId = serieId, Title = "Season 1", SeasonNumber = 1 },
            new SerieEpisode { Id = episodeId, SerieId = serieId, SeasonId = seasonId, Title = "Episode 1", EpisodeNumber = 1 });
        return (serieId, episodeId);
    }

    private void AddCompletedSession(Guid mediaId, DateTime completedAt)
    {
        _context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            MediaId = mediaId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = completedAt.AddHours(-1),
            CompletedAt = completedAt,
            DurationSeconds = 3600,
            WatchedDurationSeconds = 3500,
            State = PlaybackState.Ended
        });
    }

    private void AddRecommendationAndCandidateExternalId()
        => AddRecommendationAndCandidateExternalId(_seedMovieId);

    private void AddRecommendationAndCandidateExternalId(Guid seedMediaId)
        => AddRecommendationAndCandidateExternalId(seedMediaId, _candidateMovieId, "ext-candidate");

    private void AddRecommendationAndCandidateExternalId(Guid seedMediaId, Guid candidateMediaId, string externalId)
    {
        _context.MediaRecommendations.Add(new MediaRecommendation
        {
            MediaId = seedMediaId,
            ProviderName = "tmdb",
            RecommendedIds = [externalId]
        });
        _context.ExternalIds.Add(new ExternalId
        {
            Id = Guid.NewGuid(),
            MediaId = candidateMediaId,
            ProviderName = "tmdb",
            Value = externalId
        });
    }
}
