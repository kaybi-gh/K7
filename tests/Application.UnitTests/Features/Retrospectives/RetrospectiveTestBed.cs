using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Entities.Reviews;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

/// <summary>
/// An in-memory catalog with one user and the retrospective builder wired as in the application.
/// </summary>
internal sealed class RetrospectiveTestBed : IDisposable
{
    private readonly SqliteConnection _connection;

    public RetrospectiveTestBed()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        Context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        Context.Database.EnsureCreated();

        UserId = AddUser("owner");

        TasteProfiles = Substitute.For<ITasteProfileService>();
        TasteProfiles.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TasteProfile.Empty);

        var cache = new BoundedMemoryCache();
        Builder = new RetrospectiveBuilder(
            Context,
            TasteProfiles,
            new RetrospectiveHighlightsBuilder(Context, Time),
            new ServerActivityPrivacy(Context, cache),
            cache,
            Time);
    }

    public ApplicationDbContext Context { get; }
    public Guid UserId { get; }
    public ITasteProfileService TasteProfiles { get; }
    public FixedTimeProvider Time { get; } = new(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
    public RetrospectiveBuilder Builder { get; }

    public Guid AddUser(string name)
    {
        var id = Guid.NewGuid();
        Context.Users.Add(new User { Id = id, IdentityUserId = name, DisplayName = name });
        Context.SaveChanges();
        return id;
    }

    public Guid AddTrack(string title, string artist = "Artist", string album = "Album", int? year = null)
    {
        var artistEntity = Context.Medias.OfType<MusicArtist>().FirstOrDefault(a => a.Title == artist);
        if (artistEntity is null)
        {
            artistEntity = new MusicArtist { Id = Guid.NewGuid(), Title = artist };
            Context.Medias.Add(artistEntity);
        }

        var albumEntity = Context.Medias.OfType<MusicAlbum>().FirstOrDefault(a => a.Title == album);
        if (albumEntity is null)
        {
            albumEntity = new MusicAlbum
            {
                Id = Guid.NewGuid(),
                Title = album,
                ArtistId = artistEntity.Id,
                ReleaseDate = year is { } y ? new DateOnly(y, 1, 1) : null
            };
            Context.Medias.Add(albumEntity);
        }

        var track = new MusicTrack { Id = Guid.NewGuid(), Title = title, AlbumId = albumEntity.Id, ArtistId = artistEntity.Id };
        Context.Medias.Add(track);
        Context.SaveChanges();
        return track.Id;
    }

    public Guid AddMovie(string title, int? year = null)
    {
        var movie = new Movie { Id = Guid.NewGuid(), Title = title, ReleaseDate = year is { } y ? new DateOnly(y, 1, 1) : null };
        Context.Medias.Add(movie);
        Context.SaveChanges();
        return movie.Id;
    }

    public IReadOnlyList<Guid> AddSerie(string title, int episodes)
    {
        var serie = new Serie { Id = Guid.NewGuid(), Title = title };
        var season = new SerieSeason { Id = Guid.NewGuid(), Title = "Season 1", SerieId = serie.Id, SeasonNumber = 1 };
        Context.Medias.Add(serie);
        Context.Medias.Add(season);

        var ids = new List<Guid>();
        for (var number = 1; number <= episodes; number++)
        {
            var episode = new SerieEpisode
            {
                Id = Guid.NewGuid(),
                Title = $"Episode {number}",
                SerieId = serie.Id,
                SeasonId = season.Id,
                EpisodeNumber = number
            };
            Context.Medias.Add(episode);
            ids.Add(episode.Id);
        }

        Context.SaveChanges();
        return ids;
    }

    /// <summary>Adds one completed session. Give a reference id to continue an earlier play.</summary>
    public Guid AddPlay(
        Guid mediaId,
        DateTime startedAtUtc,
        double seconds = 200,
        Guid? userId = null,
        Guid? referenceId = null,
        bool completed = true,
        string? coWatchingWith = null)
    {
        var reference = referenceId ?? Guid.NewGuid();
        Context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            UserId = userId ?? UserId,
            MediaId = mediaId,
            SessionId = Guid.NewGuid(),
            ReferenceId = reference,
            StartedAt = DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc),
            CompletedAt = completed ? DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc).AddSeconds(seconds) : null,
            DurationSeconds = seconds,
            WatchedDurationSeconds = seconds,
            PositionSeconds = seconds,
            State = PlaybackState.Ended,
            CoWatchingWithSnapshot = coWatchingWith
        });
        Context.SaveChanges();
        return reference;
    }

    /// <summary>Adds a rating of the owner on a scale of ten, set at the given instant.</summary>
    public Guid AddRating(Guid mediaId, double value, DateTime atUtc)
    {
        var at = new DateTimeOffset(DateTime.SpecifyKind(atUtc, DateTimeKind.Utc));
        var rating = new UserRating
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            MediaId = mediaId,
            Value = value,
            MinimumValue = 0,
            MaximumValue = 10,
            Created = at,
            LastModified = at
        };
        Context.Ratings.Add(rating);
        Context.SaveChanges();
        return rating.Id;
    }

    /// <summary>Adds the rating a metadata provider gives a title, on a scale of ten.</summary>
    public void AddPublicRating(Guid mediaId, double value)
    {
        Context.Ratings.Add(new MetadataProviderRating
        {
            Id = Guid.NewGuid(),
            MediaId = mediaId,
            Value = value,
            MinimumValue = 0,
            MaximumValue = 10,
            MetadataProvider = Enum.GetValues<MetadataProvider>()[0]
        });
        Context.SaveChanges();
    }

    /// <summary>Adds a review of the owner, with the rating a review always carries.</summary>
    public void AddReview(Guid mediaId, DateTime atUtc)
    {
        var at = new DateTimeOffset(DateTime.SpecifyKind(atUtc, DateTimeKind.Utc));
        var ratingId = Context.Ratings.OfType<UserRating>()
            .Where(r => r.UserId == UserId && r.MediaId == mediaId)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefault() ?? AddRating(mediaId, 6, atUtc);

        Context.MediaReviews.Add(new MediaReview
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            MediaId = mediaId,
            UserRatingId = ratingId,
            Text = "Review",
            Created = at,
            LastModified = at
        });
        Context.SaveChanges();
    }

    public Task<K7.Shared.Dtos.RetrospectiveDto> BuildYearAsync(int year, string timeZoneId = "UTC") =>
        Builder.BuildAsync(UserId, RetrospectivePeriod.ForYear(year, RetrospectivePeriod.ResolveTimeZone(timeZoneId)));

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
