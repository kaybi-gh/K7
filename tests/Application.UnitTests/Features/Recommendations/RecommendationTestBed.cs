using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Entities.Settings;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

/// <summary>
/// An in-memory catalog with one user and one library, and the recommendation services wired
/// as in the application. Each helper adds rows without saving: call <see cref="SaveAsync"/>.
/// </summary>
internal sealed class RecommendationTestBed : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Dictionary<string, MetadataTag> _tags = [];
    private uint _fileHash;

    public RecommendationTestBed(params IRecommendationSource[] extraSources)
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        Context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        Context.Database.EnsureCreated();

        UserId = Guid.NewGuid();
        LibraryId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        Context.Users.Add(new User { Id = UserId, IdentityUserId = "ident", DisplayName = "viewer" });
        Context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        Context.Libraries.Add(new Library
        {
            Id = LibraryId,
            LibraryGroupId = groupId,
            MediaType = LibraryMediaType.Movie,
            Title = "Movies",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        Context.SaveChanges();

        var accessFilter = new MediaAccessFilter(Context);
        var cache = new BoundedMemoryCache();
        Cache = cache;
        SeedProvider = new RecommendationSeedProvider(Context);
        TasteProfileService = new TasteProfileService(Context, cache);
        ServerActivitySource = new ServerActivityRecommendationSource(Context, SeedProvider, new ServerActivityPrivacy(Context, cache));
        ProviderSource = new ProviderRecommendationSource(Context, SeedProvider);
        TasteSource = new TasteProfileRecommendationSource(Context, TasteProfileService);
        Engine = new RecommendationEngine(
            Context,
            [ProviderSource, TasteSource, ServerActivitySource, .. extraSources],
            TasteProfileService,
            accessFilter,
            NullLogger<RecommendationEngine>.Instance);
        TrendingProvider = Substitute.For<IExternalTrendingProvider>();
        TrendingProvider.ProviderName.Returns("tmdb");
        var trendingService = new ExternalTrendingService(
            Context, [TrendingProvider], cache, NullLogger<ExternalTrendingService>.Instance);
        HomeService = new HomeRecommendationService(
            Context, Engine, SeedProvider, ProviderSource, TasteSource, ServerActivitySource, trendingService, Substitute.For<IUser>());
    }

    public ApplicationDbContext Context { get; }
    public Guid UserId { get; }
    public Guid LibraryId { get; }
    public RecommendationSeedProvider SeedProvider { get; }
    public TasteProfileService TasteProfileService { get; }
    public ProviderRecommendationSource ProviderSource { get; }
    public TasteProfileRecommendationSource TasteSource { get; }
    public ServerActivityRecommendationSource ServerActivitySource { get; }
    public IExternalTrendingProvider TrendingProvider { get; }
    public BoundedMemoryCache Cache { get; }
    public RecommendationEngine Engine { get; }
    public HomeRecommendationService HomeService { get; }

    public Task SaveAsync() => Context.SaveChangesAsync();

    public RecommendationQuery Query(HashSet<MediaType>? mediaTypes = null, int pageSize = 20) =>
        new(UserId, null, null, mediaTypes, 1, pageSize);

    /// <summary>Adds a movie that is in the library and, unless told otherwise, has a file.</summary>
    public Guid AddMovie(string title, string[]? genres = null, bool playable = true, int? year = null)
    {
        var id = Guid.NewGuid();
        Context.Medias.Add(new Movie
        {
            Id = id,
            Title = title,
            ReleaseDate = year.HasValue ? new DateOnly(year.Value, 1, 1) : null
        });
        Context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = id, LibraryId = LibraryId });
        if (playable)
            AddFile(id);
        AddTags(id, MetadataTagKind.Genre, genres);
        return id;
    }

    /// <summary>Adds a serie with one season and the given number of episodes, each with a file.</summary>
    public (Guid SerieId, List<Guid> EpisodeIds) AddSerie(string title, int episodes = 1, string[]? genres = null)
    {
        var serieId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        Context.Medias.Add(new Serie { Id = serieId, Title = title });
        Context.Medias.Add(new SerieSeason { Id = seasonId, SerieId = serieId, Title = "Season 1", SeasonNumber = 1 });
        Context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = serieId, LibraryId = LibraryId });

        var episodeIds = new List<Guid>();
        for (var i = 1; i <= episodes; i++)
        {
            var episodeId = Guid.NewGuid();
            Context.Medias.Add(new SerieEpisode
            {
                Id = episodeId,
                SerieId = serieId,
                SeasonId = seasonId,
                Title = $"Episode {i}",
                EpisodeNumber = i
            });
            AddFile(episodeId);
            episodeIds.Add(episodeId);
        }

        AddTags(serieId, MetadataTagKind.Genre, genres);
        return (serieId, episodeIds);
    }

    /// <summary>Adds an artist-less or credited album with the given number of tracks.</summary>
    public (Guid AlbumId, List<Guid> TrackIds) AddAlbum(string title, Guid? artistId = null, int tracks = 1, string[]? genres = null)
    {
        var albumId = Guid.NewGuid();
        Context.Medias.Add(new MusicAlbum { Id = albumId, Title = title, ArtistId = artistId });
        Context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = albumId, LibraryId = LibraryId });

        var trackIds = new List<Guid>();
        for (var i = 1; i <= tracks; i++)
        {
            var trackId = Guid.NewGuid();
            Context.Medias.Add(new MusicTrack { Id = trackId, AlbumId = albumId, Title = $"Track {i}", TrackNumber = i });
            AddFile(trackId);
            trackIds.Add(trackId);
        }

        AddTags(albumId, MetadataTagKind.Genre, genres);
        return (albumId, trackIds);
    }

    public Guid AddArtist(string name)
    {
        var id = Guid.NewGuid();
        Context.Medias.Add(new MusicArtist { Id = id, Title = name });
        return id;
    }

    public Guid AddPerson(string name)
    {
        var id = Guid.NewGuid();
        Context.Persons.Add(new Person { Id = id, Name = name });
        return id;
    }

    public void AddActor(Guid mediaId, Guid personId, int order) =>
        Context.PersonRoles.Add(new Actor { Id = Guid.NewGuid(), MediaId = mediaId, PersonId = personId, Order = order, CharacterName = "Character" });

    public void AddDirector(Guid mediaId, Guid personId) =>
        Context.PersonRoles.Add(new CrewMember { Id = Guid.NewGuid(), MediaId = mediaId, PersonId = personId, Department = "Directing", Job = "Director" });

    public void AddTags(Guid mediaId, MetadataTagKind kind, params string[]? names)
    {
        foreach (var name in names ?? [])
        {
            var key = $"{kind}:{name}";
            if (!_tags.TryGetValue(key, out var tag))
            {
                tag = new MetadataTag { Id = Guid.NewGuid(), Kind = kind, NormalizedKey = name.ToLowerInvariant(), DisplayName = name };
                _tags[key] = tag;
                Context.MetadataTags.Add(tag);
            }

            Context.MediaMetadataTags.Add(new MediaMetadataTag { MediaId = mediaId, MetadataTagId = tag.Id });
        }
    }

    public Guid TagId(MetadataTagKind kind, string name) => _tags[$"{kind}:{name}"].Id;

    /// <summary>Adds another user of the server, optionally opted out of server activity.</summary>
    public Guid AddOtherUser(bool contributesToServerActivity = true)
    {
        var id = Guid.NewGuid();
        Context.Users.Add(new User { Id = id, IdentityUserId = $"ident-{id}", DisplayName = $"user-{id}" });
        if (!contributesToServerActivity)
        {
            Context.UserSettings.Add(new UserSetting
            {
                Id = Guid.NewGuid(),
                UserId = id,
                Key = UserSettingKeys.FederationPrivacy.Name,
                Value = JsonSerializer.Serialize(
                    new FederationPrivacySettingsDto { ContributeToServerActivity = false },
                    K7JsonSerializerOptions.CreateDefault())
            });
        }

        return id;
    }

    /// <summary>Marks a movie, an episode or a track as played to the end.</summary>
    public void AddCompletedState(Guid mediaId, int playCount = 1, int skipCount = 0, DateTime? lastInteractedAt = null, Guid? userId = null) =>
        Context.UserMediaStates.Add(new UserMediaState
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? UserId,
            MediaId = mediaId,
            IsCompleted = playCount > 0,
            PlayCount = playCount,
            SkipCount = skipCount,
            LastInteractedAt = lastInteractedAt ?? DateTime.UtcNow
        });

    public void AddCompletedSession(Guid mediaId, DateTime completedAt, Guid? userId = null) =>
        Context.MediaPlaybackSessions.Add(new MediaPlaybackSession
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? UserId,
            MediaId = mediaId,
            SessionId = Guid.NewGuid(),
            ReferenceId = Guid.NewGuid(),
            StartedAt = completedAt.AddHours(-1),
            CompletedAt = completedAt,
            DurationSeconds = 3600,
            WatchedDurationSeconds = 3500,
            State = PlaybackState.Ended
        });

    public void AddExternalId(Guid mediaId, string providerName, string value) =>
        Context.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), MediaId = mediaId, ProviderName = providerName, Value = value });

    public void AddRating(Guid mediaId, double value) =>
        Context.Ratings.Add(new UserRating
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            MediaId = mediaId,
            Value = value,
            MinimumValue = 0,
            MaximumValue = 10
        });

    /// <summary>Says the provider lists <paramref name="candidateMediaId"/> as a recommendation of the seed.</summary>
    public void AddProviderRecommendation(Guid seedMediaId, Guid candidateMediaId, string externalId)
    {
        Context.MediaRecommendations.Add(new MediaRecommendation
        {
            MediaId = seedMediaId,
            ProviderName = "tmdb",
            RecommendedIds = [externalId]
        });
        Context.ExternalIds.Add(new ExternalId
        {
            Id = Guid.NewGuid(),
            MediaId = candidateMediaId,
            ProviderName = "tmdb",
            Value = externalId
        });
    }

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }

    private void AddFile(Guid mediaId)
    {
        var hash = ++_fileHash;
        Context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = LibraryId,
            MediaId = mediaId,
            Name = $"file{hash}",
            Extension = ".mkv",
            Path = $"/media/file{hash}.mkv",
            Hash = hash,
            Size = 1000
        });
    }
}
