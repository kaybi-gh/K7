using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.DesignSystem.Mocks;

/// <summary>Made-up requests and watchlist figures for the catalog.</summary>
public static class MockDiscoveryStats
{
    private static readonly int[] _perDay = [1, 0, 2, 3, 0, 1, 4, 2, 0, 0, 5, 3, 1, 2, 0, 1, 3, 6, 2, 1, 0, 2, 1, 0, 3, 2, 1, 0, 1, 2];

    /// <summary>What an administrator reads for the whole server.</summary>
    public static DiscoveryStatsDto Server() => new()
    {
        RequestsShown = true,
        WatchlistShown = true,
        TotalRequests = 49,
        RequestsByStatus =
        [
            new DiscoveryStatusCountDto(MediaRequestStatus.Available, 27),
            new DiscoveryStatusCountDto(MediaRequestStatus.Approved, 11),
            new DiscoveryStatusCountDto(MediaRequestStatus.Pending, 6),
            new DiscoveryStatusCountDto(MediaRequestStatus.Declined, 4),
            new DiscoveryStatusCountDto(MediaRequestStatus.Failed, 1)
        ],
        MovieRequests = 31,
        SerieRequests = 18,
        AlbumRequests = 9,
        ArtistRequests = 4,
        FollowedArtists = 3,
        AvailableRequests = 27,
        AutomaticRequests = 29,
        ManualRequests = 9,
        AverageHoursToAvailable = 41.5,
        RequestsOverTime = Timeline(),
        TopRequesters =
        [
            new DiscoveryRequesterCountDto(Guid.NewGuid(), "Ada", 17),
            new DiscoveryRequesterCountDto(Guid.NewGuid(), "Grace", 12),
            new DiscoveryRequesterCountDto(Guid.NewGuid(), "Linus", 9)
        ],
        MostWanted =
        [
            new DiscoveryWantedTitleDto { MediaType = MediaType.Movie, ExternalId = "693134", Title = "Dune: Part Two", ReleaseYear = 2024, UserCount = 6 },
            new DiscoveryWantedTitleDto { MediaType = MediaType.Serie, ExternalId = "95396", Title = "Severance", ReleaseYear = 2022, UserCount = 4 },
            new DiscoveryWantedTitleDto { MediaType = MediaType.Movie, ExternalId = "872585", Title = "Oppenheimer", ReleaseYear = 2023, UserCount = 3 }
        ],
        WatchlistTitles = 84,
        WatchlistInCatalog = 22
    };

    /// <summary>What an account reads about itself.</summary>
    public static DiscoveryStatsDto Own() => new()
    {
        RequestsShown = true,
        WatchlistShown = true,
        TotalRequests = 9,
        RequestsByStatus =
        [
            new DiscoveryStatusCountDto(MediaRequestStatus.Available, 5),
            new DiscoveryStatusCountDto(MediaRequestStatus.Pending, 3),
            new DiscoveryStatusCountDto(MediaRequestStatus.Declined, 1)
        ],
        MovieRequests = 6,
        SerieRequests = 3,
        AvailableRequests = 5,
        AverageHoursToAvailable = 18,
        RequestsOverTime = Timeline(),
        WatchlistTitles = 23,
        WatchlistInCatalog = 7
    };

    private static List<DiscoveryStatsPointDto> Timeline()
    {
        var first = DateOnly.FromDateTime(DateTime.Today).AddDays(1 - _perDay.Length);
        return _perDay.Select((count, index) => new DiscoveryStatsPointDto(first.AddDays(index), count)).ToList();
    }
}
