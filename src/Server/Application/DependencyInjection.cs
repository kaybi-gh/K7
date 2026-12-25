using System.Reflection;
using K7.Server.Application.Common.Behaviours;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Application.Features.DiagnosticReports;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Application.Features.Home.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Application.Features.Notifications.EventHandlers;
using K7.Server.Application.Features.Notifications.Services;
using K7.Server.Application.Features.Notifications.Services.Descriptors;
using K7.Server.Application.Features.OpenSubsonic;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Application.Features.Scrobbling.EventHandlers;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Events;
using K7.Server.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace K7.Server.Application;

public static class DependencyInjection
{
    public const string MetadataPictureDownloadClient = "MetadataPictureDownload";
    public const string ScrobbleHttpClient = "Scrobble";
    public const string MediaRequestHttpClient = "MediaRequests";

    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddHttpClient(string.Empty, client =>
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"K7/{version}");
        });

        services.AddHttpClient(MetadataPictureDownloadClient, client =>
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"K7/{version}");
            client.Timeout = TimeSpan.FromMinutes(5);
        }).ConfigureAdditionalHttpMessageHandlers((handlers, _) => handlers.Clear());

        // Named Scrobble client is registered in ExternalServices with a capped resilience policy.
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        services.AddScoped<LiteMediaProjectionService>();
        services.AddScoped<LiteMediaCardDetailsService>();
        services.AddScoped<MediaAccessFilter>();
        // The web host replaces this with the request-bound implementation.
        services.TryAddScoped<IShareVisitorContext, NoShareVisitorContext>();
        services.TryAddSingleton<IShareAccessInvalidator, ShareAccessInvalidator>();
        services.AddScoped<IShareScopeResolver, ShareScopeResolver>();
        services.AddScoped<IShareVisitorAccess, ShareVisitorAccess>();
        services.AddScoped<IMediaShareManager, MediaShareManager>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRetrospectivePolicy, RetrospectivePolicy>();
        services.AddScoped<IRetrospectiveHighlightsBuilder, RetrospectiveHighlightsBuilder>();
        services.AddScoped<IRetrospectiveBuilder, RetrospectiveBuilder>();
        services.AddScoped<ISharedRetrospectiveProvider, SharedRetrospectiveProvider>();
        services.AddScoped<IShareSessionValidator, ShareSessionValidator>();
        services.AddScoped<IMediaLibraryAvailabilityService, MediaLibraryAvailabilityService>();
        services.AddScoped<ILibraryNotificationAudience, LibraryNotificationAudience>();

        services.AddMediatR(cfg =>
        {
            // Explicit closed Outbound/Scrobble handler registrations below.
            // Skip scan for those types or Publish runs each matching event twice.
            cfg.TypeEvaluator = static type =>
                type != typeof(OutboundNotificationEventHandler<>)
                && type != typeof(ScrobblePlaybackCompletedHandler<>)
                && type != typeof(ScrobblePlaybackStateChangedHandler);
            cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(UnhandledExceptionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(MediaAccessBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(AdminRequestQueueBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(TransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(PerformanceBehaviour<,>));
        });

        services.AddSingleton<BackgroundTaskQueue>();
        services.AddSingleton<IBackgroundTaskQueue>(sp => sp.GetRequiredService<BackgroundTaskQueue>());
        services.AddSingleton<BackgroundTaskTypeRegistry>();
        services.AddSingleton<IBackgroundTaskCancellationRegistry, BackgroundTaskCancellationRegistry>();
        services.AddSingleton<IMediaIdentityLock, MediaIdentityLock>();
        services.AddSingleton<BackgroundTasksProcessingService>();
        services.AddHostedService(sp => sp.GetRequiredService<BackgroundTasksProcessingService>());
        services.AddHostedService<MetadataRefreshSchedulerService>();
        services.AddHostedService<PeerSyncSchedulerService>();
        services.AddHostedService<ArtistFollowSchedulerService>();
        services.AddHostedService<SerieFollowSchedulerService>();
        services.AddHostedService<MediaRequestSubmissionService>();
        services.AddHostedService<MediaServiceLibrarySyncService>();
        services.AddHostedService<MusicDiscoveryWarmupService>();
        services.AddHostedService<LibraryScanSchedulerService>();
        services.AddHostedService<MediaTmdbIdRepairService>();
        services.AddHostedService<MediaSortTitleRepairService>();
        services.AddSingleton<LibraryFolderWatcherService>();
        services.AddSingleton<ILibraryFolderWatcher>(sp => sp.GetRequiredService<LibraryFolderWatcherService>());
        services.AddHostedService(sp => sp.GetRequiredService<LibraryFolderWatcherService>());
        services.AddSingleton<ActiveStreamTracker>();
        services.AddSingleton<IActiveStreamTracker>(sp => sp.GetRequiredService<ActiveStreamTracker>());
        services.AddScoped<DiagnosticReportService>();
        services.AddSingleton<IFederatedPlaybackSessionStore, FederatedPlaybackSessionStore>();
        services.AddSingleton<IFederatedMediaCache, FederatedMediaCache>();
        services.AddScoped<IFederatedRequesterHlsService, FederatedRequesterHlsService>();
        services.AddScoped<IActiveStreamsSnapshotService, ActiveStreamsSnapshotService>();
        services.AddSingleton<HubPresenceTracker>();
        services.AddSingleton<IHubPresenceTracker>(sp => sp.GetRequiredService<HubPresenceTracker>());
        services.AddSingleton<ServerDiskMetricsProvider>();
        services.AddSingleton<IServerDiskMetricsProvider>(sp => sp.GetRequiredService<ServerDiskMetricsProvider>());
        services.AddSingleton<ServerMetricsCollector>();
        services.AddSingleton<IServerMetricsCollector>(sp => sp.GetRequiredService<ServerMetricsCollector>());
        services.AddScoped<ISyncPlayInviteStore, SyncPlayInviteStore>();
        services.AddSingleton<SyncPlayCoordinator>();
        services.AddSingleton<ISyncPlayCoordinator>(sp => sp.GetRequiredService<SyncPlayCoordinator>());
        services.AddHostedService<SyncPlayStaleGroupCleanupService>();
        services.AddSingleton<BoundedMemoryCache>();
        services.AddSingleton<IBoundedMemoryCache>(sp => sp.GetRequiredService<BoundedMemoryCache>());
        services.AddSingleton<MediaQueryCacheInvalidator>();
        services.AddSingleton<IMediaQueryCacheInvalidator>(sp => sp.GetRequiredService<MediaQueryCacheInvalidator>());
        services.AddSingleton<MetadataProviderCooldownStore>();
        services.AddSingleton(sp =>
        {
            var limiter = new OutboundRateLimiter(sp.GetService<TimeProvider>());
            limiter.ConfigureHost("musicbrainz.org", TimeSpan.FromMilliseconds(1100));
            limiter.ConfigureHost("api4.thetvdb.com", TimeSpan.FromMilliseconds(500));
            limiter.ConfigureHost("artworks.thetvdb.com", TimeSpan.FromMilliseconds(200));
            limiter.ConfigureHost("api.themoviedb.org", TimeSpan.FromMilliseconds(40));
            limiter.ConfigureHost("image.tmdb.org", TimeSpan.FromMilliseconds(50));
            limiter.ConfigureHost("www.wikidata.org", TimeSpan.FromSeconds(1));
            limiter.ConfigureHost("query.wikidata.org", TimeSpan.FromSeconds(1));
            limiter.ConfigureHost("wikipedia.org", TimeSpan.FromSeconds(1));
            limiter.ConfigureHost("commons.wikimedia.org", TimeSpan.FromSeconds(2));
            limiter.ConfigureHost("upload.wikimedia.org", TimeSpan.FromSeconds(2));
            limiter.ConfigureHost("coverartarchive.org", TimeSpan.FromMilliseconds(500));
            // LRCLIB allows about 90 requests per minute to an identified client.
            limiter.ConfigureHost("lrclib.net", TimeSpan.FromMilliseconds(700));
            return limiter;
        });
        services.AddScoped<IBackgroundTaskExecutionContext, BackgroundTaskExecutionContext>();
        services.AddScoped<IFileIndexer, FileIndexer>();
        services.AddScoped<ILibraryScanProgressReporter, LibraryScanProgressReporter>();
        services.AddScoped<IMediaAccessGuard, MediaAccessGuard>();
        services.AddScoped<IUserMediaStateUpdater, UserMediaStateUpdater>();
        services.AddScoped<ISharedProfileMediaStateUpdater, SharedProfileMediaStateUpdater>();
        services.AddScoped<IInheritedSettingsService, InheritedSettingsService>();
        services.AddScoped<IInheritedSettingsMigrator, InheritedSettingsMigrator>();
        services.AddScoped<IPlaybackPolicySettingsProvider, PlaybackPolicySettingsProvider>();
        services.AddScoped<IPlaybackBookmarkService, PlaybackBookmarkService>();
        services.AddScoped<ISharedProfilePlaybackResolver, SharedProfilePlaybackResolver>();
        services.AddScoped<ISyncPlayPlaybackContextResolver, SyncPlayPlaybackContextResolver>();
        services.AddScoped<IStreamPlaybackService, StreamPlaybackService>();
        services.AddScoped<IPlaybackBoostService, PlaybackBoostService>();
        services.AddScoped<IMediaMetadataTagSyncService, MediaMetadataTagSyncService>();
        services.AddScoped<SerieSupplementalCastEnrichmentService>();
        services.AddScoped<MediaIdentityLookupService>();
        services.AddScoped<MediaExternalIdResolver>();
        services.AddScoped<SerieMetadataIdentityService>();
        services.AddScoped<MusicMetadataIdentityService>();
        services.AddScoped<MusicAlbumSearchResultScorer>();
        services.AddScoped<MediaPictureReadyNotifier>();
        services.AddSingleton<MetadataPictureVariantBackfillThrottle>();
        services.AddScoped<MetadataPictureDeletionService>();
        services.AddScoped<ICoverPictureUploadService, CoverPictureUploadService>();
        services.AddScoped<DiagnosticIssueEntityResolver>();
        services.AddScoped<OrphanIndexedFileFixBuilder>();
        services.AddScoped<DiagnosticFixBatchBuilder>();
        services.AddScoped<IHomeLayoutMaintenanceService, HomeLayoutMaintenanceService>();
        services.AddSingleton<ITranscodeSettingsProvider, TranscodeSettingsProvider>();
        services.AddScoped<IHomeRecommendationService, HomeRecommendationService>();
        services.AddScoped<RecommendationSeedProvider>();
        services.AddScoped<ITasteProfileService, TasteProfileService>();
        services.AddScoped<ProviderRecommendationSource>();
        services.AddScoped<TasteProfileRecommendationSource>();
        services.AddScoped<IRecommendationSource>(sp => sp.GetRequiredService<ProviderRecommendationSource>());
        services.AddScoped<IRecommendationSource>(sp => sp.GetRequiredService<TasteProfileRecommendationSource>());
        services.AddScoped<ServerActivityPrivacy>();
        services.AddScoped<ServerActivityRecommendationSource>();
        services.AddScoped<IRecommendationSource>(sp => sp.GetRequiredService<ServerActivityRecommendationSource>());
        services.AddScoped<TraktRecommendationSource>();
        services.AddScoped<IRecommendationSource>(sp => sp.GetRequiredService<TraktRecommendationSource>());
        services.AddScoped<ITraktRecommendationReader>(sp => sp.GetRequiredService<TraktRecommendationSource>());
        services.AddScoped<DiscoveryGenreRowService>();
        services.AddScoped<DiscoveryRowsService>();
        services.AddScoped<MusicDiscoveryRowsService>();
        services.AddScoped<DiscoveryPreferencesService>();
        services.AddScoped<ExternalTrendingService>();
        services.AddScoped<MediaSimilarityService>();
        services.AddScoped<IRecommendationEngine, RecommendationEngine>();
        services.AddScoped<IDiscoverySettingsService, DiscoverySettingsService>();
        services.AddScoped<IDiscoveryAccessService, DiscoveryAccessService>();
        services.AddScoped<ExternalCatalogService>();
        services.AddScoped<ExternalMusicCatalogService>();
        services.AddScoped<ExternalIdentifierLookup>();
        services.AddScoped<ExternalTitleStateResolver>();
        services.AddScoped<MediaRequestProcessor>();
        services.AddScoped<MediaRequestSubmitter>();
        services.AddSingleton<MediaRequestGate>();
        services.AddSingleton<MediaRequestSubmissionSignal>();
        services.AddScoped<MediaRequestPolicyService>();
        services.AddScoped<AccountNameResolver>();
        services.AddScoped<MediaRequestQuotaService>();
        services.AddScoped<MediaRequestVoices>();
        services.AddScoped<MediaRequestOfferReader>();
        services.AddScoped<MediaRequestProgressReader>();
        services.AddScoped<MediaRequestAvailabilityService>();
        services.AddScoped<MediaRequestEventPublisher>();
        services.AddScoped<WishCollectionService>();
        services.AddScoped<WishArrivalService>();
        services.AddScoped<MediaIssueReader>();
        services.AddScoped<MediaRequestReader>();
        services.AddScoped<MediaIssueEventPublisher>();
        services.AddScoped<ArtistFollowService>();
        services.AddScoped<SerieSeasonService>();
        services.AddScoped<SerieFollowService>();
        services.AddScoped<SerieRequestOptionsService>();
        services.AddScoped<ArrApiClient>();
        services.AddScoped<ArrOptionsReader>();
        services.AddSingleton<MediaServiceSnapshotCache>();
        services.AddSingleton<MediaServiceLibraryIndex>();
        services.AddScoped<MediaServiceLibraryRefresher>();
        services.AddScoped<IMediaServiceDriver, RadarrFulfiller>();
        services.AddScoped<IMediaServiceDriver, SonarrFulfiller>();
        services.AddScoped<IMediaServiceDriver, LidarrFulfiller>();
        services.AddScoped<IMediaRequestFulfillerSource, ConfiguredFulfillerSource>();
        services.AddScoped<RequestDestinationService>();
        services.AddScoped<IOpenSubsonicService, OpenSubsonicService>();

        // Outbound Notifications
        services.AddSingleton<NotificationConditionEvaluator>();
        services.AddSingleton<NotificationPayloadRenderer>();
        services.AddSingleton<NotificationEventDataSerializer>();
        services.AddSingleton<OutboundNotificationBatcher>();
        services.AddScoped<NotificationEventEnricher>();
        services.AddScoped<OutboundNotificationDispatcher>();
        services.AddScoped<LastFmClient>();
        services.AddScoped<TraktClient>();
        services.AddScoped<ScrobblePayloadFactory>();
        services.AddScoped<ScrobbleDispatcher>();
        services.AddSingleton<IScrobbleProgressThrottle, ScrobbleProgressThrottle>();
        services.AddSingleton<IScrobbleCompletionGate, ScrobbleCompletionGate>();

        services.AddSingleton<INotificationEventDescriptor, MediaAddedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, LibraryCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, LibraryDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, LibraryFilesIndexTriggeredEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, LibraryScanCompletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaPlaybackCompletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaybackStateChangedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaylistCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaylistUpdatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaylistDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaylistItemAddedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PlaylistItemRemovedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DeviceCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DeviceUpdatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DeviceDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, CollectionCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, CollectionDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DynamicPlaylistCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DynamicPlaylistUpdatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DynamicPlaylistDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, DownloadReadyEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, IndexedFileCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, IndexedFileDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, PeerConnectivityChangedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, TranscodeFailedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MusicIntelligenceUnavailableEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, ClientErrorReportedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRequestPendingEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRequestApprovedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRequestDeclinedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRequestFailedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRequestAvailableEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, WishTitleAvailableEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaIssueOpenedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaIssueClosedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, UserCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, UserDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, ApiKeyCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, ApiKeyRevokedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, ClientAppPasswordCreatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, ClientAppPasswordRevokedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaRatedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaReviewUpsertedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaReviewDeletedEventDescriptor>();
        services.AddSingleton<INotificationEventDescriptor, MediaHiddenChangedEventDescriptor>();
        services.AddSingleton<ClientErrorNotificationPublisher>();

        services.AddSingleton<IDomainEventPublisher, DomainEventPublisher>();

        // Register outbound notification handler for each event type
        services.AddTransient<INotificationHandler<MediaAddedEvent>, OutboundNotificationEventHandler<MediaAddedEvent>>();
        services.AddTransient<INotificationHandler<MediaCreatedEvent>, OutboundNotificationEventHandler<MediaCreatedEvent>>();
        services.AddTransient<INotificationHandler<LibraryCreatedEvent>, OutboundNotificationEventHandler<LibraryCreatedEvent>>();
        services.AddTransient<INotificationHandler<LibraryDeletedEvent>, OutboundNotificationEventHandler<LibraryDeletedEvent>>();
        services.AddTransient<INotificationHandler<LibraryFilesIndexTriggeredEvent>, OutboundNotificationEventHandler<LibraryFilesIndexTriggeredEvent>>();
        services.AddTransient<INotificationHandler<LibraryScanCompletedEvent>, OutboundNotificationEventHandler<LibraryScanCompletedEvent>>();
        services.AddTransient<INotificationHandler<PlaybackStateChangedEvent>, OutboundNotificationEventHandler<PlaybackStateChangedEvent>>();
        services.AddTransient<INotificationHandler<PlaylistCreatedEvent>, OutboundNotificationEventHandler<PlaylistCreatedEvent>>();
        services.AddTransient<INotificationHandler<PlaylistUpdatedEvent>, OutboundNotificationEventHandler<PlaylistUpdatedEvent>>();
        services.AddTransient<INotificationHandler<PlaylistDeletedEvent>, OutboundNotificationEventHandler<PlaylistDeletedEvent>>();
        services.AddTransient<INotificationHandler<PlaylistItemAddedEvent>, OutboundNotificationEventHandler<PlaylistItemAddedEvent>>();
        services.AddTransient<INotificationHandler<PlaylistItemRemovedEvent>, OutboundNotificationEventHandler<PlaylistItemRemovedEvent>>();
        services.AddTransient<INotificationHandler<DeviceCreatedEvent>, OutboundNotificationEventHandler<DeviceCreatedEvent>>();
        services.AddTransient<INotificationHandler<DeviceUpdatedEvent>, OutboundNotificationEventHandler<DeviceUpdatedEvent>>();
        services.AddTransient<INotificationHandler<DeviceDeletedEvent>, OutboundNotificationEventHandler<DeviceDeletedEvent>>();
        services.AddTransient<INotificationHandler<CollectionCreatedEvent>, OutboundNotificationEventHandler<CollectionCreatedEvent>>();
        services.AddTransient<INotificationHandler<CollectionDeletedEvent>, OutboundNotificationEventHandler<CollectionDeletedEvent>>();
        services.AddTransient<INotificationHandler<DynamicPlaylistCreatedEvent>, OutboundNotificationEventHandler<DynamicPlaylistCreatedEvent>>();
        services.AddTransient<INotificationHandler<DynamicPlaylistUpdatedEvent>, OutboundNotificationEventHandler<DynamicPlaylistUpdatedEvent>>();
        services.AddTransient<INotificationHandler<DynamicPlaylistDeletedEvent>, OutboundNotificationEventHandler<DynamicPlaylistDeletedEvent>>();
        services.AddTransient<INotificationHandler<DownloadReadyEvent>, OutboundNotificationEventHandler<DownloadReadyEvent>>();
        services.AddTransient<INotificationHandler<IndexedFileCreatedEvent>, OutboundNotificationEventHandler<IndexedFileCreatedEvent>>();
        services.AddTransient<INotificationHandler<IndexedFileDeletedEvent>, OutboundNotificationEventHandler<IndexedFileDeletedEvent>>();
        services.AddTransient<INotificationHandler<PeerConnectivityChangedEvent>, OutboundNotificationEventHandler<PeerConnectivityChangedEvent>>();
        services.AddTransient<INotificationHandler<TranscodeFailedEvent>, OutboundNotificationEventHandler<TranscodeFailedEvent>>();
        services.AddTransient<INotificationHandler<MusicIntelligenceUnavailableEvent>, OutboundNotificationEventHandler<MusicIntelligenceUnavailableEvent>>();
        services.AddTransient<INotificationHandler<ClientErrorReportedEvent>, OutboundNotificationEventHandler<ClientErrorReportedEvent>>();
        services.AddTransient<INotificationHandler<MediaRequestPendingEvent>, OutboundNotificationEventHandler<MediaRequestPendingEvent>>();
        services.AddTransient<INotificationHandler<MediaRequestApprovedEvent>, OutboundNotificationEventHandler<MediaRequestApprovedEvent>>();
        services.AddTransient<INotificationHandler<MediaRequestDeclinedEvent>, OutboundNotificationEventHandler<MediaRequestDeclinedEvent>>();
        services.AddTransient<INotificationHandler<MediaRequestFailedEvent>, OutboundNotificationEventHandler<MediaRequestFailedEvent>>();
        services.AddTransient<INotificationHandler<MediaRequestAvailableEvent>, OutboundNotificationEventHandler<MediaRequestAvailableEvent>>();
        services.AddTransient<INotificationHandler<WishTitleAvailableEvent>, OutboundNotificationEventHandler<WishTitleAvailableEvent>>();
        services.AddTransient<INotificationHandler<MediaIssueOpenedEvent>, OutboundNotificationEventHandler<MediaIssueOpenedEvent>>();
        services.AddTransient<INotificationHandler<MediaIssueClosedEvent>, OutboundNotificationEventHandler<MediaIssueClosedEvent>>();
        services.AddTransient<INotificationHandler<UserCreatedEvent>, OutboundNotificationEventHandler<UserCreatedEvent>>();
        services.AddTransient<INotificationHandler<UserDeletedEvent>, OutboundNotificationEventHandler<UserDeletedEvent>>();
        services.AddTransient<INotificationHandler<ApiKeyCreatedEvent>, OutboundNotificationEventHandler<ApiKeyCreatedEvent>>();
        services.AddTransient<INotificationHandler<ApiKeyRevokedEvent>, OutboundNotificationEventHandler<ApiKeyRevokedEvent>>();
        services.AddTransient<INotificationHandler<ClientAppPasswordCreatedEvent>, OutboundNotificationEventHandler<ClientAppPasswordCreatedEvent>>();
        services.AddTransient<INotificationHandler<ClientAppPasswordRevokedEvent>, OutboundNotificationEventHandler<ClientAppPasswordRevokedEvent>>();
        services.AddTransient<INotificationHandler<MediaRatedEvent>, OutboundNotificationEventHandler<MediaRatedEvent>>();
        services.AddTransient<INotificationHandler<MediaReviewUpsertedEvent>, OutboundNotificationEventHandler<MediaReviewUpsertedEvent>>();
        services.AddTransient<INotificationHandler<MediaReviewDeletedEvent>, OutboundNotificationEventHandler<MediaReviewDeletedEvent>>();
        services.AddTransient<INotificationHandler<MediaHiddenChangedEvent>, OutboundNotificationEventHandler<MediaHiddenChangedEvent>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<BaseMedia>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<BaseMedia>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<MusicTrack>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<MusicTrack>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<Movie>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<Movie>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<SerieEpisode>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<SerieEpisode>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<Serie>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<Serie>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<SerieSeason>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<SerieSeason>>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<MusicAlbum>>, OutboundNotificationEventHandler<MediaPlaybackCompletedEvent<MusicAlbum>>>();

        services.AddTransient<INotificationHandler<PlaybackStateChangedEvent>, ScrobblePlaybackStateChangedHandler>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<BaseMedia>>, ScrobblePlaybackCompletedHandler<BaseMedia>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<MusicTrack>>, ScrobblePlaybackCompletedHandler<MusicTrack>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<Movie>>, ScrobblePlaybackCompletedHandler<Movie>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<SerieEpisode>>, ScrobblePlaybackCompletedHandler<SerieEpisode>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<Serie>>, ScrobblePlaybackCompletedHandler<Serie>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<SerieSeason>>, ScrobblePlaybackCompletedHandler<SerieSeason>>();
        services.AddTransient<INotificationHandler<MediaPlaybackCompletedEvent<MusicAlbum>>, ScrobblePlaybackCompletedHandler<MusicAlbum>>();

        services.AddScoped<IFederatedMediaResolver, FederatedMediaResolver>();
        services.AddScoped<IContentVisibilityEvaluator, ContentVisibilityEvaluator>();
        services.AddScoped<IFederationSocialPolicyService, FederationSocialPolicyService>();
        services.AddScoped<IUserFederationPrivacyService, UserFederationPrivacyService>();
        services.AddScoped<IVisibilityGrantService, VisibilityGrantService>();
        services.AddScoped<IPeerConnectivityService, PeerConnectivityService>();
        services.AddScoped<IFederationSocialConsumerService, FederationSocialConsumerService>();
        services.AddScoped<ISocialUserProfileVisibilityService, SocialUserProfileVisibilityService>();
        services.AddScoped<ISocialUserDirectoryService, SocialUserDirectoryService>();
        services.AddScoped<ISocialUserProfileReader, SocialUserProfileReader>();
        services.AddScoped<ISocialUserProfileService, SocialUserProfileService>();
        services.AddSingleton<IFederationViewerAssertionService, FederationViewerAssertionService>();
        services.AddScoped<IPeerAuthorizationService, PeerAuthorizationService>();

        return services;
    }
}
