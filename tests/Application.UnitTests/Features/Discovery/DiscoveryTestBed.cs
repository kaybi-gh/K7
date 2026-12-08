using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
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

        MusicProvider = Substitute.For<IExternalMusicCatalogProvider>();
        MusicProvider.ProviderName.Returns(MusicProviderName);
        MusicProvider.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([]));
        MusicProvider.GetArtistReleasesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([]));

        Time = new TestTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        Notifier = Substitute.For<IMediaRequestNotifier>();

        var accessFilter = new MediaAccessFilter(Context);
        Music = new ExternalMusicCatalogService(
            MusicProvider, SettingsService, Catalog.Cache, Time, NullLogger<ExternalMusicCatalogService>.Instance);
        ExternalCatalog = new ExternalCatalogService(
            Provider, Music, serverSettings, SettingsService, Catalog.Cache, Time, NullLogger<ExternalCatalogService>.Instance);
        Access = new DiscoveryAccessService(Context, CurrentUser, Identity, accessFilter, SettingsService);
        States = new ExternalTitleStateResolver(Context, accessFilter);
        UserSettings = new UserSettingsService(Context, new MemoryCache(new MemoryCacheOptions()));
        Policy = new MediaRequestPolicyService(UserSettings);
        Quota = new MediaRequestQuotaService(Context, Policy, Time);
        Processor = new MediaRequestProcessor(
            Context, new ListedFulfillers(Fulfillers), ExternalCatalog, Music, Notifier, Time, NullLogger<MediaRequestProcessor>.Instance);
        Progress = new MediaRequestProgressReader(new ListedFulfillers(Fulfillers), Catalog.Cache, NullLogger<MediaRequestProgressReader>.Instance);
        Availability = new MediaRequestAvailabilityService(Context, Processor, Time);
    }

    public RecommendationTestBed Catalog { get; }
    public ApplicationDbContext Context => Catalog.Context;
    public Guid UserId => Catalog.UserId;

    /// <summary>Requests are on here, unlike the server default, so most tests need no setup.</summary>
    public DiscoverySettingsDto Settings { get; set; } = new() { RequestsEnabled = true };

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
    public DiscoveryAccessService Access { get; }
    public ExternalTitleStateResolver States { get; }
    public IUserSettingsService UserSettings { get; }
    public MediaRequestPolicyService Policy { get; }
    public MediaRequestQuotaService Quota { get; }
    public MediaRequestProcessor Processor { get; }
    public MediaRequestGate Gate { get; } = new();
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
                Context,
                published ?? Substitute.For<IDomainEventPublisher>(),
                NullLogger<MediaRequestEventPublisher>.Instance),
            Time,
            NullLogger<MediaRequestSubmitter>.Instance).SubmitWaitingAsync();
    public MediaRequestProgressReader Progress { get; }
    public MediaRequestAvailabilityService Availability { get; }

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

    private static string ProviderOf(MediaType mediaType) =>
        ExternalMusicCatalogService.IsMusic(mediaType) ? MusicProviderName : "tmdb";

    public void Dispose() => Catalog.Dispose();

    private sealed class ListedFulfillers(List<IMediaRequestFulfiller> fulfillers) : IMediaRequestFulfillerSource
    {
        public Task<IMediaRequestFulfiller?> FindForAsync(MediaType mediaType, CancellationToken cancellationToken = default) =>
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
