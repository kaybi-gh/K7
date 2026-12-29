using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;

namespace K7.Clients.DesignSystem.Mocks;

/// <summary>Sample titles outside the catalog, so the discovery components show every state.</summary>
public sealed class MockDiscoveryService : IDiscoveryService
{
    private readonly Dictionary<Guid, UserMediaRequestPolicyDto> _policies = [];
    private int _requestNews = 2;
    private DiscoverySettingsDto _settings = new()
    {
        RequestsEnabled = true,
        IssuesEnabled = true,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true },
            new MediaServiceDto { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", HasApiKey = true },
            new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", HasApiKey = true }
        ]
    };

    /// <summary>Libraries of every state: default, linked, not linked, federated.</summary>
    private readonly List<AdminDestinationLibraryDto> _libraries =
    [
        new()
        {
            LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000001"),
            Title = "Films",
            MediaType = LibraryMediaType.Movie,
            Destination = new LibraryDestinationDto
            {
                LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000001"),
                ServiceId = "radarr",
                RootFolderPath = "/media",
                QualityProfileId = 1,
                QualityProfileName = "HD-1080p",
                IsDefault = true
            }
        },
        new()
        {
            LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000002"),
            Title = "Films 4K",
            MediaType = LibraryMediaType.Movie,
            Destination = new LibraryDestinationDto
            {
                LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000002"),
                ServiceId = "radarr-2",
                RootFolderPath = "/movies-uhd",
                QualityProfileId = 2,
                QualityProfileName = "UHD"
            }
        },
        new() { LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000003"), Title = "Courts metrages", MediaType = LibraryMediaType.Movie },
        new()
        {
            LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000004"),
            Title = "Films famille",
            MediaType = LibraryMediaType.Movie,
            IsFederated = true
        },
        new() { LibraryId = Guid.Parse("11111111-0000-0000-0000-000000000005"), Title = "Series", MediaType = LibraryMediaType.Serie }
    ];

    public static IReadOnlyList<ExternalTitleDto> SampleTitles { get; } =
    [
        Title("101", "The Long Night", 2024) with { RequestAction = ExternalTitleRequestAction.Request },
        Title("102", "Paper Lanterns", 2023, inWishes: true) with { RequestAction = ExternalTitleRequestAction.QuotaReached },
        Title("103", "Low Tide", 2025, status: MediaRequestStatus.Pending) with
        {
            RequestAction = ExternalTitleRequestAction.Join,
            JoinableRequestId = Guid.Parse("7c1d2e3f-0000-4000-8000-000000000103")
        },
        Title("104", "Northern Line", 2022, status: MediaRequestStatus.Approved) with { RequestAction = ExternalTitleRequestAction.State },
        Title("105", "Glass Orchard", 2021, MediaType.Serie) with { RequestAction = ExternalTitleRequestAction.Request },
        Title("106", "Second Wind", 2020, status: MediaRequestStatus.Available) with
        {
            CatalogMediaId = Guid.NewGuid(),
            RequestAction = ExternalTitleRequestAction.State
        },
        Title("107", "Quiet Harbour", 2024, status: MediaRequestStatus.Pending) with
        {
            RequestedByYou = true,
            RequestAction = ExternalTitleRequestAction.State
        }
    ];

    public Task<DiscoveryCardDto> GetDiscoveryCardAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new DiscoveryCardDto());

    public Task<Guid> UploadDiscoveryCardPictureAsync(Stream stream, string fileName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Guid.NewGuid());

    public Task UpdateDiscoveryCardAsync(UpdateDiscoveryCardRequest card, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DiscoveryAvailabilityDto> GetDiscoveryAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            DiscoverAllowed = true,
            AllowedDiscoverKinds = MediaRequestRights.Discover,
            DefaultDiscoverKinds = MediaRequestRights.Discover,
            RequestsEnabled = true,
            IssuesEnabled = true,
            MovieDiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = true,
            Quotas = SampleQuotas
        });

    /// <summary>Where a member stands against its quotas: a few movies left, the seasons used up, albums and artists.</summary>
    public static IReadOnlyList<MediaRequestQuotaStatusDto> SampleQuotas { get; } =
    [
        new() { MediaType = MediaType.Movie, Limit = 5, Remaining = 3, Days = 7, NextReturnAt = DateTimeOffset.Now.AddDays(2) },
        new() { MediaType = MediaType.Serie, Limit = 4, Remaining = 0, Days = 30, NextReturnAt = DateTimeOffset.Now.AddDays(12) },
        new() { MediaType = MediaType.MusicAlbum, Limit = 10, Remaining = 10, Days = 7 },
        new() { MediaType = MediaType.MusicArtist, Limit = 2, Remaining = 1, Days = 30, NextReturnAt = DateTimeOffset.Now.AddDays(20) }
    ];

    // The rows of one tab hold that kind only, as the server builds them.
    public Task<IReadOnlyList<DiscoveryRowDto>> GetDiscoveryRowsAsync(MediaType mediaType, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ExternalTitleDto> items = [.. SampleTitles.Select(t => t with { MediaType = mediaType })];
        return Task.FromResult<IReadOnlyList<DiscoveryRowDto>>(
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.GenreShortcuts, Genres = SampleGenres(mediaType) },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouWatched, Subject = "Dune", Items = items },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouLike, Subject = "Drama", Items = items },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = items },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Upcoming, Items = items }
        ]);
    }

    public Task<IReadOnlyList<DiscoveryRowDto>> GetMusicDiscoveryRowsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DiscoveryRowDto>>(
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.GenreShortcuts, Genres = SampleGenres(MediaType.MusicAlbum) },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.MusicSimilarArtists, Subject = "Paper Lanterns", Items = SampleArtists },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.MusicGaps, Items = SampleAlbums },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.MusicNewReleases, Items = SampleAlbums }
        ]);

    // Six pages of sample titles, so the Browse view has something to load while scrolling.
    // Albums keep the kind asked for, as the server narrows them.
    public Task<ExternalBrowsePageDto> BrowseExternalTitlesAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default)
    {
        var samples = request.MediaType == MediaType.MusicAlbum
            ? [.. SampleAlbums.Select(a => request.ReleaseKind is { } kind ? a with { ReleaseKind = kind } : a)]
            : SampleTitles;
        return Task.FromResult(new ExternalBrowsePageDto
        {
            Page = request.Page,
            HasMore = request.Page < 6,
            Items = [.. Enumerable.Range(0, 20).Select(i =>
            {
                var sample = samples[i % samples.Count];
                return sample with
                {
                    MediaType = request.MediaType,
                    ExternalId = $"{request.Page}{i:00}",
                    Title = $"{sample.Title} {((request.Page - 1) * 20) + i + 1}"
                };
            })]
        });
    }

    public Task<IReadOnlyList<ExternalGenreDto>> GetExternalGenresAsync(MediaType mediaType, CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleGenres(mediaType));

    /// <summary>Genres of the provider for one kind, as the Browse view and the row of genres get them.</summary>
    public static IReadOnlyList<ExternalGenreDto> SampleGenres(MediaType mediaType) => mediaType == MediaType.MusicAlbum
        ?
        [
            new ExternalGenreDto { Id = "electronic", Name = "Electronic" },
            new ExternalGenreDto { Id = "jazz", Name = "Jazz" },
            new ExternalGenreDto { Id = "rock", Name = "Rock" },
            new ExternalGenreDto { Id = "hip hop", Name = "Hip hop" },
            new ExternalGenreDto { Id = "soul", Name = "Soul" },
            new ExternalGenreDto { Id = "classical", Name = "Classical" }
        ]
        :
        [
            new ExternalGenreDto { Id = "18", Name = "Drama" },
            new ExternalGenreDto { Id = "35", Name = "Comedy" },
            new ExternalGenreDto { Id = "53", Name = "Thriller" },
            new ExternalGenreDto { Id = "878", Name = "Science Fiction" },
            new ExternalGenreDto { Id = "16", Name = "Animation" },
            new ExternalGenreDto { Id = "99", Name = "Documentary" },
            new ExternalGenreDto { Id = "27", Name = "Horror" },
            new ExternalGenreDto { Id = "10749", Name = "Romance" }
        ];

    public Task<IReadOnlyList<ExternalTitleDto>> SearchExternalTitlesAsync(string query, CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleTitles);

    public Task<IReadOnlyList<ExternalTitleDto>> SearchExternalMusicAsync(string query, CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleMusic);

    public Task<IReadOnlyList<ExternalTitleDto>> GetSerieLinkedMoviesAsync(Guid serieId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ExternalTitleDto>>(SampleTitles.Where(t => t.MediaType == MediaType.Movie).Take(3).ToList());

    public Task<ExternalTitleDetailsDto?> GetExternalTitleAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ExternalTitleDetailsDto?>(mediaType switch
        {
            MediaType.MusicArtist => externalId == FollowedArtistId ? FollowedArtist : SampleArtist,
            MediaType.MusicAlbum => SampleAlbum,
            _ => SampleMovie(mediaType, externalId)
        });

    public Task<ExternalPersonDto?> GetExternalPersonAsync(string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ExternalPersonDto?>(new ExternalPersonDto
        {
            ExternalId = externalId,
            Name = SampleCredits.FirstOrDefault(credit => credit.PersonExternalId == externalId)?.Name ?? "Mara Lindqvist",
            Biography = "Born in Gothenburg, she left the theatre for the screen with a first short film shot in a week. "
                + "Three features followed, each set over a single night.",
            Birthday = new DateOnly(1981, 3, 14),
            BirthPlace = "Gothenburg, Sweden",
            Titles = SampleTitles
        });

    /// <summary>Who made the sample movie and who plays in it. The second one is on the server.</summary>
    public static IReadOnlyList<ExternalCreditDto> SampleCredits { get; } =
    [
        new ExternalCreditDto { PersonExternalId = "501", Name = "Mara Lindqvist", Job = ExternalCreditJobs.Director },
        new ExternalCreditDto { PersonExternalId = "502", Name = "Idris Okafor", Character = "Sam", CatalogPersonId = Guid.NewGuid() },
        new ExternalCreditDto { PersonExternalId = "503", Name = "Chloe Marchand", Character = "The nurse" },
        new ExternalCreditDto { PersonExternalId = "504", Name = "Tomas Reyes", Character = "Dr. Hale" },
        new ExternalCreditDto { PersonExternalId = "505", Name = "Anouk Vidal" }
    ];

    // Public domain recordings stand for the previews. The last track has none.
    public Task<ExternalAlbumPreviewsDto> GetAlbumPreviewsAsync(string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ExternalAlbumPreviewsDto
        {
            Source = "Deezer",
            Tracks =
            [
                new ExternalTrackPreviewDto { Position = 1, Url = "https://archive.org/download/musopen-chopin/Waltz%20Op.%2064%20no.%201%20in%20D%20flat%20major.mp3" },
                new ExternalTrackPreviewDto { Position = 2, Url = "https://archive.org/download/musopen-chopin/Nocturne%20Op.%209%20no.%202%20in%20E%20flat%20major.mp3" },
                new ExternalTrackPreviewDto { Position = 3, Url = "https://archive.org/download/musopen-chopin/Fantasie%20Impromptu%20Op.%2066.mp3" }
            ]
        });

    private static ExternalTitleDetailsDto SampleArtist => new()
    {
        MediaType = MediaType.MusicArtist,
        ExternalId = SampleArtistId,
        Title = "Paper Lanterns",
        Overview = "Electronic duo from Lyon.",
        Genres = ["Electronic", "House"],
        CanRequest = true,
        Releases =
        [
            Album("201", "Night Bus", 2023),
            Album("202", "Second Floor", 2019) with { CatalogMediaId = Guid.NewGuid() },
            Album("203", "First Light", 2016) with { RequestStatus = MediaRequestStatus.Approved },
            Album("204", "Tunnels", 2021, MusicReleaseKinds.Ep),
            Album("205", "Last Train", 2022, MusicReleaseKinds.Single),
            Album("206", "Live at the Depot", 2020, MusicReleaseKinds.Other)
        ]
    };

    /// <summary>The artist of the samples whose request was accepted and follows its new releases.</summary>
    public const string FollowedArtistId = "210";

    private static ExternalTitleDetailsDto FollowedArtist => SampleArtist with
    {
        ExternalId = FollowedArtistId,
        CanRequest = false,
        CanUnfollow = true,
        RequestStatus = MediaRequestStatus.Available,
        Request = SampleRequests[0] with
        {
            MediaType = MediaType.MusicArtist,
            ExternalId = FollowedArtistId,
            Title = "Paper Lanterns",
            Status = MediaRequestStatus.Available,
            FollowNewReleases = true,
            AlbumCount = 4,
            AvailableAlbumCount = 3
        }
    };

    private static ExternalTitleDetailsDto SampleAlbum => new()
    {
        MediaType = MediaType.MusicAlbum,
        ExternalId = "201",
        Title = "Night Bus",
        ReleaseYear = 2023,
        Subtitle = "Paper Lanterns",
        ArtistExternalId = SampleArtistId,
        ReleaseKind = MusicReleaseKinds.Album,
        Genres = ["Electronic"],
        CanRequest = true,
        QuotaRemaining = 4,
        Tracks =
        [
            new ExternalTrackDto { Position = 1, Title = "Terminus", DurationSeconds = 241 },
            new ExternalTrackDto { Position = 2, Title = "Window Seat", DurationSeconds = 198 },
            new ExternalTrackDto { Position = 3, Title = "Orange Lights", DurationSeconds = 305 },
            new ExternalTrackDto { Position = 4, Title = "Last Stop" }
        ]
    };

    private static ExternalTitleDetailsDto SampleMovie(MediaType mediaType, string externalId) =>
        new()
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
            Credits = SampleCredits,
            CanRequest = true
        };

    public Task<IReadOnlyList<MediaRequestDto>> GetMyMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleRequests);

    public Task<MediaRequestNewsDto> GetMyMediaRequestNewsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestNewsDto { Count = _requestNews, ToHandle = 3 });

    public Task MarkMyMediaRequestsSeenAsync(CancellationToken cancellationToken = default)
    {
        _requestNews = 0;
        return Task.CompletedTask;
    }

    public Task<MediaRequestProgressDto?> GetMediaRequestProgressAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleRequests.FirstOrDefault(r => r.Id == requestId)?.Progress);

    public Task<MediaRequestResult> CreateMediaRequestAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0], null));

    public Task<MediaRequestResult> CreateMediaRequestAsync(
        MediaType mediaType, string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0], null));

    public Task<DestinationProfilesDto?> GetDestinationProfilesAsync(Guid libraryId, CancellationToken cancellationToken = default) =>
        Task.FromResult<DestinationProfilesDto?>(new DestinationProfilesDto
        {
            Success = true,
            Profiles = [new ArrQualityProfileDto { Id = 1, Name = "HD-1080p" }, new ArrQualityProfileDto { Id = 2, Name = "UHD" }],
            DefaultProfileId = 1
        });

    public Task<MediaRequestResult> CreateArtistRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0], null));

    /// <summary>Five seasons of a series in every state a season can be in.</summary>
    public static IReadOnlyList<ExternalSeasonDto> SampleSeasons { get; } =
    [
        new ExternalSeasonDto { Number = 1, Name = "Season 1", EpisodeCount = 8, AvailableEpisodeCount = 8, Year = 2019, State = ExternalSeasonState.Present },
        new ExternalSeasonDto { Number = 2, Name = "Season 2", EpisodeCount = 10, AvailableEpisodeCount = 4, Year = 2021, State = ExternalSeasonState.Partial },
        new ExternalSeasonDto { Number = 3, Name = "Season 3", EpisodeCount = 10, Year = 2023, State = ExternalSeasonState.Requested },
        new ExternalSeasonDto { Number = 4, Name = "Season 4", EpisodeCount = 9, Year = 2025, State = ExternalSeasonState.Absent },
        new ExternalSeasonDto { Number = 5, Name = "Season 5", EpisodeCount = 0, State = ExternalSeasonState.Absent }
    ];

    /// <summary>A series followed while watched, by another account.</summary>
    public static IReadOnlyList<SerieFollowDto> SampleSerieFollows { get; } =
    [
        new SerieFollowDto
        {
            Id = Guid.Parse("5d1c64b5-0b61-4c43-9a5e-6c0b8d7a3a01"),
            Kind = SerieFollowKind.Watching,
            ExternalId = "105",
            Title = "Glass Orchard",
            UserId = Guid.Parse("5d1c64b5-0b61-4c43-9a5e-6c0b8d7a3a02"),
            UserName = "Alex",
            IsActive = true,
            Created = new DateTimeOffset(2026, 11, 2, 20, 0, 0, TimeSpan.Zero),
            CanStop = true
        },
        new SerieFollowDto
        {
            Id = Guid.Parse("5d1c64b5-0b61-4c43-9a5e-6c0b8d7a3a03"),
            Kind = SerieFollowKind.Upcoming,
            ExternalId = "105",
            Title = "Glass Orchard",
            UserId = Guid.Parse("5d1c64b5-0b61-4c43-9a5e-6c0b8d7a3a04"),
            UserName = "Sam",
            IsActive = false,
            Created = new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero),
            CanStop = true
        }
    ];

    public Task<MediaRequestResult> JoinMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0] with { IsOwn = true, RequesterCount = 2 }, null));

    public Task<MediaRequestResult> CreateSerieRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaRequestResult(SampleRequests[0], null));

    public Task<SerieRequestOptionsDto?> GetSerieRequestOptionsAsync(Guid serieId, CancellationToken cancellationToken = default) =>
        Task.FromResult<SerieRequestOptionsDto?>(new SerieRequestOptionsDto
        {
            ExternalId = "105",
            Title = "Glass Orchard",
            Seasons = SampleSeasons,
            Follows = SampleSerieFollows,
            RequestRights = MediaRequestRights.Series,
            QuotaRemaining = 3,
            CanRequest = true
        });

    public Task<SerieFollowResult> FollowSerieAsync(string externalId, SerieFollowRequest follow, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SerieFollowResult(SampleSerieFollows, null));

    public Task StopSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ApproveSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeleteMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UnfollowArtistAsync(Guid requestId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<AdminMediaRequestsDto> GetAdminMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdminMediaRequestsDto
        {
            RequestsEnabled = _settings.RequestsEnabled,
            IssuesEnabled = _settings.IssuesEnabled,
            Requests = SampleRequests,
            Issues = SampleIssues,
            SerieFollows = SampleSerieFollows,
            Demand =
            [
                new WishDemandDto { MediaType = MediaType.Movie, ExternalId = "103", Title = "Low Tide", ReleaseYear = 2024, UserCount = 3, RequestStatus = MediaRequestStatus.Pending },
                new WishDemandDto { MediaType = MediaType.Serie, ExternalId = "105", Title = "Glass Orchard", ReleaseYear = 2021, UserCount = 2 }
            ]
        });

    public async Task<MediaRequestsPageDto> GetAdminMediaRequestsPageAsync(
        MediaRequestsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        MediaRequestList.FromWhole(await GetAdminMediaRequestsAsync(cancellationToken));

    public async Task<MediaRequestsPageDto> GetMyMediaRequestsPageAsync(
        MediaRequestsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        MediaRequestList.FromWhole(await GetMyMediaRequestsAsync(cancellationToken), await GetMyMediaIssuesAsync(cancellationToken));

    public Task ApproveMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ApproveMediaRequestAsync(Guid requestId, ApproveMediaRequestRequest changes, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeclineMediaRequestAsync(Guid requestId, string? reason, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<MediaIssueDto>> GetMyMediaIssuesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleIssues);

    public Task<MediaIssueResult> CreateMediaIssueAsync(CreateMediaIssueRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new MediaIssueResult(SampleIssues[0] with
        {
            Id = Guid.NewGuid(),
            MediaId = request.MediaId,
            Category = request.Category,
            Problem = request.Problem,
            TrackIndex = request.TrackIndex,
            TrackLabel = request.TrackLabel,
            Comment = request.Comment,
            ClientReportId = request.ClientReportId,
            Created = DateTimeOffset.UtcNow
        }, null));

    public Task CancelMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<MediaIssueDto>> GetAdminMediaIssuesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SampleIssues);

    public Task ResolveMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DismissMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ReopenMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeleteMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DiscoveryPreferencesDto> GetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(DiscoveryPreferencesRules.Normalize(null));

    public Task UpdateDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ResetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UpdateDiscoveryVisibilityAsync(DiscoveryVisibilityDto visibility, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ResetDiscoveryVisibilityAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DiscoveryPreferencesDto> GetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(DiscoveryPreferencesRules.Normalize(null));

    public Task UpdateDefaultDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task ResetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<AdminUserMediaRequestsDto> GetUserMediaRequestPolicyAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdminUserMediaRequestsDto
        {
            RequestsEnabled = _settings.RequestsEnabled,
            IssuesEnabled = _settings.IssuesEnabled,
            RequestCount = SampleRequests.Count(r => r.RequestedByUserId == userId),
            IssueCount = SampleIssues.Count(i => i.ReportedByUserId == userId),
            Policy = _policies.GetValueOrDefault(userId) ?? new UserMediaRequestPolicyDto(),
            SuggestedDiscoverRights = _settings.SuggestedDiscoverRights(),
            DiscoverEnabled = _settings.DiscoverEnabled,
            ServerQuotas = MediaRequestQuotaKinds.All.ToDictionary(kind => kind, _ => new MediaRequestQuotaDto { Limit = 5, Days = 7 }),
            DefaultRights = _settings.DefaultRequestRights
        });

    public Task UpdateUserMediaRequestPolicyAsync(Guid userId, UserMediaRequestPolicyDto policy, CancellationToken cancellationToken = default)
    {
        _policies[userId] = policy;
        return Task.CompletedTask;
    }

    public Task<DiscoverySettingsDto> GetDiscoverySettingsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_settings);

    public Task UpdateDiscoverySettingsAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        // Like the server: the keys are kept and never sent back.
        _settings = settings with { Services = [.. settings.Services.Select(service => service with { ApiKey = string.Empty, HasApiKey = true })] };
        return Task.CompletedTask;
    }

    public Task<ArrConnectionResultDto> GetArrConnectionOptionsAsync(ArrConnectionRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ArrConnectionResultDto
        {
            Success = true,
            Version = "5.0.0",
            QualityProfiles = [new ArrQualityProfileDto { Id = 1, Name = "HD-1080p" }, new ArrQualityProfileDto { Id = 2, Name = "UHD" }],
            RootFolders = ["/media", "/movies-uhd"]
        });

    public Task<AdminRequestDestinationsDto> GetRequestDestinationsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdminRequestDestinationsDto { Libraries = [.. _libraries], Services = _settings.Services });

    public Task UpdateLibraryDestinationsAsync(
        LibraryMediaType mediaType, IReadOnlyList<LibraryDestinationDto> destinations, CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < _libraries.Count; i++)
        {
            if (_libraries[i].MediaType == mediaType)
                _libraries[i] = _libraries[i] with { Destination = destinations.FirstOrDefault(d => d.LibraryId == _libraries[i].LibraryId) };
        }

        return Task.CompletedTask;
    }

    public static IReadOnlyList<MediaRequestDto> SampleRequests { get; } =
    [
        Request("103", "Low Tide", MediaRequestStatus.Pending),
        Request("104", "Northern Line", MediaRequestStatus.Approved, new MediaRequestProgressDto
        {
            State = MediaRequestProgressStates.Downloading,
            Percent = 42,
            EstimatedCompletion = DateTimeOffset.UtcNow.AddMinutes(25)
        }),
        Request("105", "Glass Orchard", MediaRequestStatus.Approved, SampleSerieProgress) with
        {
            MediaType = MediaType.Serie,
            Seasons = [1, 2]
        },
        Request("107", "Harbour Lights", MediaRequestStatus.Declined),
        Request("108", "Static", MediaRequestStatus.Failed)
    ];

    /// <summary>A series asked for two seasons: one on the disk of the service, the other arriving.</summary>
    public static MediaRequestProgressDto SampleSerieProgress => new()
    {
        State = MediaRequestProgressStates.Downloading,
        Percent = 70,
        EstimatedCompletion = DateTimeOffset.UtcNow.AddMinutes(40),
        Seasons =
        [
            new MediaRequestSeasonProgressDto
            {
                SeasonNumber = 1,
                EpisodeCount = 8,
                EpisodeFileCount = 8,
                State = MediaRequestProgressStates.Imported,
                Percent = 100
            },
            new MediaRequestSeasonProgressDto
            {
                SeasonNumber = 2,
                EpisodeCount = 10,
                EpisodeFileCount = 3,
                DownloadingCount = 4,
                State = MediaRequestProgressStates.Downloading,
                Percent = 46,
                EstimatedCompletion = DateTimeOffset.UtcNow.AddMinutes(40)
            }
        ]
    };

    public static IReadOnlyList<MediaIssueDto> SampleIssues { get; } =
    [
        Issue("Second Wind", MediaType.Movie, MediaIssueCatalog.Categories.Audio, MediaIssueCatalog.Problems.AudioOutOfSync, MediaIssueStatus.Open) with
        {
            TrackIndex = 1,
            TrackLabel = "English - AC3 5.1",
            Comment = "About two seconds late after the first hour.",
            ClientReportId = Guid.NewGuid()
        },
        Issue("Pilot", MediaType.SerieEpisode, MediaIssueCatalog.Categories.Metadata, MediaIssueCatalog.Problems.WrongEpisode, MediaIssueStatus.Resolved) with
        {
            Subtitle = "Glass Orchard - S01E01",
            ResolutionNote = "Renamed the file.",
            ResolvedByName = "Admin",
            ResolvedAt = DateTimeOffset.UtcNow.AddHours(-3)
        },
        Issue("Night Bus", MediaType.MusicAlbum, MediaIssueCatalog.Categories.Other, MediaIssueCatalog.Problems.SomethingElse, MediaIssueStatus.Dismissed) with
        {
            Subtitle = "Paper Lanterns",
            Comment = "The cover is upside down.",
            ResolvedByName = "Admin",
            ResolvedAt = DateTimeOffset.UtcNow.AddDays(-1)
        }
    ];

    private const string SampleArtistId = "200";

    /// <summary>What a search for music answers: an artist, then releases.</summary>
    public static IReadOnlyList<ExternalTitleDto> SampleMusic { get; } =
    [
        new ExternalTitleDto { MediaType = MediaType.MusicArtist, ExternalId = SampleArtistId, Title = "Paper Lanterns" },
        Album("201", "Night Bus", 2023),
        Album("204", "Tunnels", 2021, MusicReleaseKinds.Ep)
    ];

    private static IReadOnlyList<ExternalTitleDto> SampleArtists { get; } =
    [
        .. new[] { "North Pier", "Glasshouse", "Les Heures", "Motel Sun" }.Select((name, index) =>
            new ExternalTitleDto { MediaType = MediaType.MusicArtist, ExternalId = $"3{index}", Title = name })
    ];

    private static IReadOnlyList<ExternalTitleDto> SampleAlbums { get; } =
    [
        Album("201", "Night Bus", 2023),
        Album("204", "Tunnels", 2021, MusicReleaseKinds.Ep),
        Album("207", "Harbour", 2018),
        Album("208", "Paper Days", 2014)
    ];

    private static ExternalTitleDto Album(string id, string title, int year, string kind = MusicReleaseKinds.Album) =>
        new()
        {
            MediaType = MediaType.MusicAlbum,
            ExternalId = id,
            Title = title,
            ReleaseYear = year,
            Subtitle = "Paper Lanterns",
            ReleaseKind = kind,
            ArtistExternalId = SampleArtistId
        };

    private static ExternalTitleDto Title(
        string id, string title, int year, MediaType mediaType = MediaType.Movie, bool inWishes = false, MediaRequestStatus? status = null) =>
        new()
        {
            MediaType = mediaType,
            ExternalId = id,
            Title = title,
            ReleaseYear = year,
            InWishes = inWishes,
            RequestStatus = status
        };

    private static MediaIssueDto Issue(string title, MediaType mediaType, string category, string problem, MediaIssueStatus status) =>
        new()
        {
            Id = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            MediaType = mediaType,
            Title = title,
            Category = category,
            Problem = problem,
            Status = status,
            ReportedByUserId = Guid.Empty,
            ReportedByName = "Camille",
            Created = DateTimeOffset.UtcNow.AddDays(-2)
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
