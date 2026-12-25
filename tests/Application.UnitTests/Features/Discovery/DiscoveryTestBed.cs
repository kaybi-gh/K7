using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Application.UnitTests.Features.Recommendations;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.Database.Context.Services;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>
/// The catalog of <see cref="RecommendationTestBed"/> with the wish collections, discovery and media
/// request services wired as in the application. The metadata provider, the signed-in user and
/// the clock are test doubles.
/// </summary>
internal sealed class DiscoveryTestBed : IDisposable
{
    private string _role = Roles.User;

    public const string MusicProviderName = "musicbrainz";

    public DiscoveryTestBed()
    {
        Catalog = new RecommendationTestBed();

        CurrentUser = Substitute.For<IUser>();
        CurrentUser.Id.Returns(Catalog.UserId);
        CurrentUser.IdentityId.Returns("ident");
        CurrentUser.IsInRole(Arg.Any<string>()).Returns(call => call.Arg<string>() == _role);

        Identity = Substitute.For<IIdentityService>();
        Identity.GetRolesAsync(Arg.Any<string>()).Returns(_ => Task.FromResult<IList<string>>([_role]));

        SettingsService = Substitute.For<IDiscoverySettingsService>();
        SettingsService.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Settings));

        var serverSettings = Substitute.For<IServerSettingsService>();
        serverSettings.GetAsync(ServerSettingKeys.DefaultLanguage, Arg.Any<CancellationToken>()).Returns("fr");

        Provider = Substitute.For<IExternalCatalogProvider>();
        Provider.ProviderName.Returns("tmdb");

        // A provider with nothing to list answers an empty page, never null.
        Provider.BrowseAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ExternalTitlePage.Empty);

        // Nor does it give genres unless a test says so: the rows then have no row of genres.
        Provider.GetGenresAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalGenre>>([]));

        MusicProvider = Substitute.For<IExternalMusicCatalogProvider>();
        MusicProvider.ProviderName.Returns(MusicProviderName);
        MusicProvider.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([]));
        MusicProvider.GetArtistReleasesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([]));

        Time = new TestTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        Notifier = Substitute.For<IMediaRequestNotifier>();

        var accessFilter = new MediaAccessFilter(Context);
        AccessFilter = accessFilter;
        Music = new ExternalMusicCatalogService(
            MusicProvider, SettingsService, Catalog.Cache, Time, NullLogger<ExternalMusicCatalogService>.Instance);
        ExternalCatalog = new ExternalCatalogService(
            Provider, Music, serverSettings, SettingsService, Catalog.Cache, Time, NullLogger<ExternalCatalogService>.Instance);
        TmdbIds = Substitute.For<ITmdbIdFinder>();
        Identifiers = new ExternalIdentifierLookup(ExternalCatalog, TmdbIds, NullLogger<ExternalIdentifierLookup>.Instance);
        Names = new AccountNameResolver(Context, Identity);
        UserSettings = new UserSettingsService(Context, new MemoryCache(new MemoryCacheOptions()));
        Policy = new MediaRequestPolicyService(UserSettings);
        Preferences = new DiscoveryPreferencesService(UserSettings, serverSettings);
        Access = new DiscoveryAccessService(Context, CurrentUser, Identity, accessFilter, SettingsService, Policy, Preferences);
        Library = new MediaServiceLibraryIndex(Time);
        States = new ExternalTitleStateResolver(Context, accessFilter, Library);
        GenreRows = new DiscoveryGenreRowService(Context, ExternalCatalog);
        Requests = new MediaRequestReader(Context, States, Names, accessFilter);
        Quota = new MediaRequestQuotaService(Context, Policy, Time);
        Processor = new MediaRequestProcessor(
            Context, new ListedFulfillers(Fulfillers), ExternalCatalog, Music, Notifier, Time, Library, NullLogger<MediaRequestProcessor>.Instance);
        Progress = new MediaRequestProgressReader(new ListedFulfillers(Fulfillers), Catalog.Cache, NullLogger<MediaRequestProgressReader>.Instance);
        Seasons = new SerieSeasonService(Context);
        // The services answer nothing until a test says what they list.
        Api = Substitute.For<ArrApiClient>(Substitute.For<IHttpClientFactory>());
        Api.ReadOptionsAsync(Arg.Any<ArrConnection>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = false, Error = "not set up" });
        Destinations = new RequestDestinationService(Context, new ArrOptionsReader(Api, new MediaServiceSnapshotCache(Time)));
        Availability = new MediaRequestAvailabilityService(Context, Processor, Seasons, Time);
        SerieFollows = new SerieFollowService(
            Context,
            ExternalCatalog,
            Seasons,
            Processor,
            Access,
            Gate,
            Submissions,
            new MediaRequestEventPublisher(Names, FollowEvents, NullLogger<MediaRequestEventPublisher>.Instance),
            Destinations,
            Time,
            Names,
            NullLogger<SerieFollowService>.Instance);
        SerieOptions = new SerieRequestOptionsService(ExternalCatalog, Seasons, SerieFollows, Policy, Quota);
    }

    public RecommendationTestBed Catalog { get; }
    public ApplicationDbContext Context => Catalog.Context;
    public Guid UserId => Catalog.UserId;

    /// <summary>Discover and requests are on here, unlike the server default, so most tests need no setup.</summary>
    public DiscoverySettingsDto Settings { get; set; } = new() { DiscoverEnabled = true, RequestsEnabled = true };

    public IUser CurrentUser { get; }
    public IIdentityService Identity { get; }
    public IDiscoverySettingsService SettingsService { get; }
    public IExternalCatalogProvider Provider { get; }
    public IExternalMusicCatalogProvider MusicProvider { get; }
    public IMediaRequestNotifier Notifier { get; }
    public TestTimeProvider Time { get; }

    /// <summary>The services a test declares, in place of the ones read from the settings.</summary>
    public List<IMediaRequestFulfiller> Fulfillers { get; } = [];

    public ExternalCatalogService ExternalCatalog { get; }
    public ExternalMusicCatalogService Music { get; }
    public ITmdbIdFinder TmdbIds { get; }
    public ExternalIdentifierLookup Identifiers { get; }
    public DiscoveryAccessService Access { get; }
    public DiscoveryPreferencesService Preferences { get; }

    public MediaAccessFilter AccessFilter { get; }
    public ExternalTitleStateResolver States { get; }

    /// <summary>What the lists of requests show of each.</summary>
    public MediaRequestReader Requests { get; }

    /// <summary>What the media services watch for on their own: empty until a test sets a list.</summary>
    public MediaServiceLibraryIndex Library { get; }
    public DiscoveryGenreRowService GenreRows { get; }
    public IUserSettingsService UserSettings { get; }

    /// <summary>The names of the accounts, from the display name or the identity store (<see cref="Identity"/>).</summary>
    public AccountNameResolver Names { get; }
    public MediaRequestPolicyService Policy { get; }
    public MediaRequestQuotaService Quota { get; }
    public MediaRequestProcessor Processor { get; }
    public MediaRequestGate Gate { get; } = new();
    public RequestDestinationService Destinations { get; }

    /// <summary>What the Radarr, Sonarr and Lidarr of the tests list (<see cref="ArrApiClient.ReadOptionsAsync"/>).</summary>
    public ArrApiClient Api { get; }
    public MediaRequestSubmissionSignal Submissions { get; } = new();

    /// <summary>
    /// Does what the service that hands the accepted requests over does on its own: tells the
    /// services about the albums an artist request or a follow brought.
    /// </summary>
    public Task<int> HandOverAsync(IDomainEventPublisher? published = null) =>
        new MediaRequestSubmitter(
            Context,
            Processor,
            new MediaRequestEventPublisher(
                Names,
                published ?? Substitute.For<IDomainEventPublisher>(),
                NullLogger<MediaRequestEventPublisher>.Instance),
            Time,
            NullLogger<MediaRequestSubmitter>.Instance).SubmitWaitingAsync();
    public MediaRequestProgressReader Progress { get; }
    public MediaRequestAvailabilityService Availability { get; }
    public SerieSeasonService Seasons { get; }
    public SerieFollowService SerieFollows { get; }
    public SerieRequestOptionsService SerieOptions { get; }

    /// <summary>What the follows of series told the notification rules.</summary>
    public IDomainEventPublisher FollowEvents { get; } = Substitute.For<IDomainEventPublisher>();

    public void SetRole(string role) => _role = role;

    /// <summary>Signs another account in. It must exist in the catalog.</summary>
    public void SignInAs(Guid userId, string role = Roles.User)
    {
        CurrentUser.Id.Returns(userId);
        _role = role;
    }

    /// <summary>Makes the provider know a title, with its certification when given.</summary>
    public ExternalTitle AddTitle(
        MediaType mediaType, string externalId, string title, string? contentRating = null, bool adult = false, string? tvdbId = null)
    {
        var summary = new ExternalTitle(mediaType, externalId, title, 2024, $"https://img/{externalId}.jpg", null, null, 7.5, adult);
        Provider.GetDetailsAsync(mediaType, externalId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(summary, ["Drama"], contentRating, 100, null, tvdbId, null));
        return summary;
    }

    /// <summary>
    /// Makes the provider know a series with seasons, each given as its number, its episode
    /// count and the day it airs (null when not dated yet).
    /// </summary>
    public ExternalTitle AddSerieTitle(
        string externalId, string title, string? tvdbId, params (int Number, int Episodes, DateOnly? AirDate)[] seasons)
    {
        var summary = new ExternalTitle(MediaType.Serie, externalId, title, 2020, $"https://img/{externalId}.jpg", null, null, 8.1);
        Provider.GetDetailsAsync(MediaType.Serie, externalId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(
                summary,
                ["Drama"],
                null,
                50,
                null,
                tvdbId,
                null,
                Seasons: seasons.Select(s => new ExternalSeason(s.Number, $"Season {s.Number}", s.Episodes, s.AirDate, null)).ToList()));
        return summary;
    }

    /// <summary>
    /// Adds a series to the catalog under <paramref name="externalId"/>, with the given number of
    /// playable episodes in each season. Returns the series and its episodes by season.
    /// </summary>
    public (Guid SerieId, Dictionary<int, List<Guid>> Episodes) AddCatalogSerie(
        string title, string externalId, params (int Number, int Episodes)[] seasons)
    {
        var serieId = Guid.NewGuid();
        Context.Medias.Add(new K7.Server.Domain.Entities.Medias.Serie { Id = serieId, Title = title });
        Context.MediaLibraryAvailabilities.Add(
            new K7.Server.Domain.Entities.MediaLibraryAvailability { MediaId = serieId, LibraryId = Catalog.LibraryId });
        Catalog.AddExternalId(serieId, "tmdb", externalId);

        var episodes = new Dictionary<int, List<Guid>>();
        foreach (var (number, count) in seasons)
        {
            var seasonId = Guid.NewGuid();
            Context.Medias.Add(new K7.Server.Domain.Entities.Medias.SerieSeason
            {
                Id = seasonId,
                SerieId = serieId,
                Title = $"Season {number}",
                SeasonNumber = number
            });
            episodes[number] = [];
            for (var i = 1; i <= count; i++)
            {
                var episodeId = Guid.NewGuid();
                Context.Medias.Add(new K7.Server.Domain.Entities.Medias.SerieEpisode
                {
                    Id = episodeId,
                    SerieId = serieId,
                    SeasonId = seasonId,
                    Title = $"Episode {i}",
                    EpisodeNumber = i
                });
                Catalog.AddFile(episodeId);
                episodes[number].Add(episodeId);
            }
        }

        return (serieId, episodes);
    }

    /// <summary>
    /// Makes an episode of the catalog the TMDb movie <paramref name="tmdbMovieId"/>, as TheTVDB
    /// links a special that is a movie, in the library of the catalog like its file.
    /// </summary>
    public void MakeSpecialMovie(Guid episodeId, string tmdbMovieId)
    {
        Catalog.AddExternalId(episodeId, "tmdbmovie", tmdbMovieId);
        Context.MediaLibraryAvailabilities.Add(
            new K7.Server.Domain.Entities.MediaLibraryAvailability { MediaId = episodeId, LibraryId = Catalog.LibraryId });
    }

    /// <summary>Makes the music provider know an artist.</summary>
    public ExternalTitle AddMusicArtist(string externalId, string name)
    {
        var summary = new ExternalTitle(MediaType.MusicArtist, externalId, name, null, $"https://img/{externalId}.jpg", null, null, null);
        MusicProvider.GetDetailsAsync(MediaType.MusicArtist, externalId, Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(summary, ["Electronic"], null, null, null, null, null));
        return summary;
    }

    /// <summary>Makes the music provider know a release of an artist, out since 2020 unless said otherwise.</summary>
    public ExternalTitle AddMusicAlbum(
        string externalId,
        string title,
        string artistId,
        string artistName = "Daft Punk",
        string kind = MusicReleaseKinds.Album,
        DateOnly? releaseDate = null)
    {
        var released = releaseDate ?? new DateOnly(2020, 1, 1);
        var summary = new ExternalTitle(
            MediaType.MusicAlbum,
            externalId,
            title,
            released.Year,
            $"https://img/{externalId}.jpg",
            null,
            null,
            null,
            Subtitle: artistName,
            ReleaseKind: kind,
            ParentExternalId: artistId,
            ReleaseDate: released);
        MusicProvider.GetDetailsAsync(MediaType.MusicAlbum, externalId, Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(summary, [], null, null, null, null, null, Tracks: [new ExternalTrack(1, "Intro", 61)]));
        return summary;
    }

    /// <summary>What the music provider lists for an artist.</summary>
    public void SetReleases(string artistId, params ExternalTitle[] releases) =>
        MusicProvider.GetArtistReleasesAsync(artistId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>(releases));

    /// <summary>Adds a playable album the music provider knows under <paramref name="externalId"/>.</summary>
    public Guid AddCatalogAlbum(string title, string externalId, Guid? artistId = null)
    {
        var (albumId, _) = Catalog.AddAlbum(title, artistId);
        Catalog.AddExternalId(albumId, MusicProviderName, externalId);
        return albumId;
    }

    /// <summary>Adds a playable movie the provider knows under <paramref name="externalId"/>.</summary>
    public Guid AddCatalogMovie(string title, string externalId)
    {
        var mediaId = Catalog.AddMovie(title);
        Catalog.AddExternalId(mediaId, "tmdb", externalId);
        return mediaId;
    }

    public MediaRequest AddRequest(
        MediaType mediaType,
        string externalId,
        MediaRequestStatus status = MediaRequestStatus.Pending,
        Guid? userId = null,
        DateTimeOffset? requestedAt = null)
    {
        var request = new MediaRequest
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? UserId,
            MediaType = mediaType,
            ProviderName = ProviderOf(mediaType),
            ExternalId = externalId,
            Title = $"Title {externalId}",
            Status = status,
            RequestedAt = requestedAt ?? Time.GetUtcNow()
        };
        Context.MediaRequests.Add(request);
        return request;
    }

    /// <summary>
    /// Adds a title the server does not have to the default wish collection of the account,
    /// made (unsaved, like the entry) when it has none yet.
    /// </summary>
    public CollectionItem AddWish(MediaType mediaType, string externalId, Guid? userId = null, Guid? mediaId = null)
    {
        var collection = DefaultWishesOf(userId ?? UserId);
        var item = new CollectionItem
        {
            Id = Guid.NewGuid(),
            CollectionId = collection.Id,
            Collection = collection,
            MediaId = mediaId,
            Order = collection.Items.Count,
            AddedAt = Time.GetUtcNow(),
            ProviderName = ProviderOf(mediaType),
            ExternalId = externalId,
            ExternalMediaType = mediaType,
            ExternalTitle = $"Title {externalId}"
        };
        collection.Items.Add(item);
        Context.CollectionItems.Add(item);
        return item;
    }

    /// <summary>The default wish collection of the account, made (unsaved) when it has none.</summary>
    public Collection DefaultWishesOf(Guid userId)
    {
        var collection = Context.Collections.Local.FirstOrDefault(c => c.UserId == userId && c.IsDefault)
            ?? Context.Collections.FirstOrDefault(c => c.UserId == userId && c.IsDefault);
        if (collection is not null)
            return collection;

        collection = new Collection
        {
            Id = Guid.NewGuid(),
            Title = Collection.DefaultWishesTitle,
            UserId = userId,
            Kind = CollectionKind.Wishes,
            IsDefault = true,
            VisibilityScope = VisibilityScope.Nobody
        };
        Context.Collections.Add(collection);
        return collection;
    }

    public Task SaveAsync() => Context.SaveChangesAsync();

    /// <summary>Adds a local library of the given type, in a group of its own (unsaved).</summary>
    public K7.Server.Domain.Entities.Library AddLibrary(string title, LibraryMediaType mediaType, Guid? peerServerId = null)
    {
        var group = new K7.Server.Domain.Entities.LibraryGroup { Id = Guid.NewGuid(), Title = title, MediaType = mediaType };
        var library = new K7.Server.Domain.Entities.Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = group.Id,
            MediaType = mediaType,
            Title = title,
            MetadataProviderName = mediaType == LibraryMediaType.Music ? MusicProviderName : "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            PeerServerId = peerServerId
        };
        Context.LibraryGroups.Add(group);
        Context.Libraries.Add(library);
        return library;
    }

    /// <summary>Sends the requests of a library to a service (unsaved).</summary>
    public LibraryRequestDestination AddDestination(
        Guid libraryId,
        LibraryMediaType mediaType,
        string serviceId,
        bool isDefault = false,
        string rootFolder = "/media",
        int qualityProfileId = 1,
        string? qualityProfileName = "HD",
        int? metadataProfileId = null,
        string? seriesType = null)
    {
        var destination = new LibraryRequestDestination
        {
            Id = Guid.NewGuid(),
            LibraryId = libraryId,
            MediaType = mediaType,
            ServiceId = serviceId,
            RootFolderPath = rootFolder,
            QualityProfileId = qualityProfileId,
            QualityProfileName = qualityProfileName,
            MetadataProfileId = metadataProfileId,
            SeriesType = seriesType,
            IsDefault = isDefault
        };
        Context.LibraryRequestDestinations.Add(destination);
        return destination;
    }

    private static string ProviderOf(MediaType mediaType) =>
        ExternalMusicCatalogService.IsMusic(mediaType) ? MusicProviderName : "tmdb";

    public void Dispose() => Catalog.Dispose();

    private sealed class ListedFulfillers(List<IMediaRequestFulfiller> fulfillers) : IMediaRequestFulfillerSource
    {
        public Task<IMediaRequestFulfiller?> FindForAsync(
            MediaType mediaType, Guid? libraryId = null, int? qualityProfileId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(fulfillers.FirstOrDefault(fulfiller => fulfiller.Supports(mediaType)));

        public Task<IMediaRequestFulfiller?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(fulfillers.FirstOrDefault(fulfiller => fulfiller.Name == name));
    }
}

internal sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
