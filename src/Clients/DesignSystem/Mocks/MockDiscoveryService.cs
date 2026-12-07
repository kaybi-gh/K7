using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;

namespace K7.Clients.DesignSystem.Mocks;

/// <summary>Sample titles outside the catalog, so the discovery components show every state.</summary>
public sealed class MockDiscoveryService : IDiscoveryService
{
    private DiscoverySettingsDto _settings = new()
    {
        RequestsEnabled = true,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "sample-key" },
            new MediaServiceDto { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", ApiKey = "sample-key" },
            new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", ApiKey = "sample-key" }
        ],
        MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 1, RootFolderPath = "/media" }
    };

    public static IReadOnlyList<ExternalTitleDto> SampleTitles { get; } =
    [
        Title("101", "The Long Night", 2024),
        Title("102", "Paper Lanterns", 2023, inWatchlist: true),
        Title("103", "Low Tide", 2025, status: MediaRequestStatus.Pending),
        Title("104", "Northern Line", 2022, status: MediaRequestStatus.Approved),
        Title("105", "Glass Orchard", 2021, MediaType.Serie),
        Title("106", "Second Wind", 2020, status: MediaRequestStatus.Available)
    ];

    public Task<DiscoveryAvailabilityDto> GetDiscoveryAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new DiscoveryAvailabilityDto { WatchlistEnabled = true, DiscoverEnabled = true, RequestsEnabled = true });

    public Task<IReadOnlyList<DiscoveryRowDto>> GetDiscoveryRowsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DiscoveryRowDto>>(
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouWatched, Subject = "Dune", Items = SampleTitles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouLike, Subject = "Drama", Items = SampleTitles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = SampleTitles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Upcoming, Items = SampleTitles }
        ]);

    // Six pages of sample titles, so the Browse view has something to load while scrolling.
    public Task<ExternalBrowsePageDto> BrowseExternalTitlesAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ExternalBrowsePageDto
        {
            Page = request.Page,
            HasMore = request.Page < 6,
            Items = [.. Enumerable.Range(0, 20).Select(i =>
            {
                var sample = SampleTitles[i % SampleTitles.Count];
                return sample with
                {
                    MediaType = request.MediaType,
                    ExternalId = $"{request.Page}{i:00}",
                    Title = $"{sample.Title} {((request.Page - 1) * 20) + i + 1}"
                };
            })]
        });

    public Task<IReadOnlyList<ExternalGenreDto>> GetExternalGenresAsync(MediaType mediaType, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ExternalGenreDto>>(
        [
            new ExternalGenreDto { Id = "18", Name = "Drama" },
            new ExternalGenreDto { Id = "35", Name = "Comedy" },
            new ExternalGenreDto { Id = "53", Name = "Thriller" }
        ]);

    public Task<IReadOnlyList<ExternalTitleDto>> SearchExternalTitlesAsync(string query, CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleTitles);

    public Task<ExternalTitleDetailsDto?> GetExternalTitleAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ExternalTitleDetailsDto?>(new ExternalTitleDetailsDto
        {
            MediaType = mediaType,
            ExternalId = externalId,
            Title = "The Long Night",
            ReleaseYear = 2024,
            Overview = "A night shift that never ends.",
            Genres = ["Drama", "Thriller"],
            RuntimeMinutes = 118,
            Tagline = "Some shifts never clock out.",
            Rating = 7.4,
            ContentRating = "PG-13",
            Trailers = [new TrailerDto { Key = "aqz-KE-bpKQ", Name = "Trailer", Site = "YouTube", Type = "Trailer" }],
            CanRequest = true
        });

    public Task<IReadOnlyList<WatchlistItemDto>> GetMyWatchlistAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WatchlistItemDto>>(
        [
            new WatchlistItemDto
            {
                Id = Guid.NewGuid(),
                MediaType = MediaType.Movie,
                ExternalId = "102",
                Title = "Paper Lanterns",
                ReleaseYear = 2023,
                AddedAt = DateTimeOffset.UtcNow.AddDays(-2)
            }
        ]);

    public Task AddToWatchlistAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RemoveFromWatchlistAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<MediaRequestDto>> GetMyMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleRequests);

    public Task<MediaRequestResult> CreateMediaRequestAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0], null));

    public Task DeleteMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<AdminMediaRequestsDto> GetAdminMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdminMediaRequestsDto
        {
            Requests = SampleRequests,
            Demand =
            [
                new WatchlistDemandDto { MediaType = MediaType.Movie, ExternalId = "103", Title = "Low Tide", ReleaseYear = 2024, UserCount = 3, RequestStatus = MediaRequestStatus.Pending },
                new WatchlistDemandDto { MediaType = MediaType.Serie, ExternalId = "105", Title = "Glass Orchard", ReleaseYear = 2021, UserCount = 2 }
            ]
        });

    public Task ApproveMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeclineMediaRequestAsync(Guid requestId, string? reason, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<DiscoveryPreferencesDto> GetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(DiscoveryPreferencesRules.Normalize(null));

    public Task UpdateDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ResetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DiscoveryPreferencesDto> GetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(DiscoveryPreferencesRules.Normalize(null));

    public Task UpdateDefaultDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ResetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DiscoverySettingsDto> GetDiscoverySettingsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_settings);

    public Task UpdateDiscoverySettingsAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        _settings = settings;
        return Task.CompletedTask;
    }

    public Task<ArrConnectionResultDto> GetArrConnectionOptionsAsync(ArrConnectionRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ArrConnectionResultDto
        {
            Success = true,
            Version = "5.0.0",
            QualityProfiles = [new ArrQualityProfileDto { Id = 1, Name = "HD-1080p" }],
            RootFolders = ["/media"]
        });

    public static IReadOnlyList<MediaRequestDto> SampleRequests { get; } =
    [
        Request("103", "Low Tide", MediaRequestStatus.Pending),
        Request("104", "Northern Line", MediaRequestStatus.Approved, new MediaRequestProgressDto
        {
            State = MediaRequestProgressStates.Downloading,
            Percent = 42,
            EstimatedCompletion = DateTimeOffset.UtcNow.AddMinutes(25)
        }),
        Request("107", "Harbour Lights", MediaRequestStatus.Declined),
        Request("108", "Static", MediaRequestStatus.Failed)
    ];

    private static ExternalTitleDto Title(
        string id, string title, int year, MediaType mediaType = MediaType.Movie, bool inWatchlist = false, MediaRequestStatus? status = null) =>
        new()
        {
            MediaType = mediaType,
            ExternalId = id,
            Title = title,
            ReleaseYear = year,
            InWatchlist = inWatchlist,
            RequestStatus = status
        };

    private static MediaRequestDto Request(string id, string title, MediaRequestStatus status, MediaRequestProgressDto? progress = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            MediaType = MediaType.Movie,
            ExternalId = id,
            Title = title,
            ReleaseYear = 2024,
            Status = status,
            RequestedByUserId = Guid.Empty,
            RequestedByName = "Camille",
            Created = DateTimeOffset.UtcNow.AddDays(-1),
            DeclineReason = status == MediaRequestStatus.Declined ? "Already planned for next month" : null,
            FailureReason = status == MediaRequestStatus.Failed ? "HTTP 401" : null,
            Progress = progress
        };
}
