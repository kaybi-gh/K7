using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// Figures about media requests and wishes, for one account or for the whole server.
/// The period narrows the requests; the wish figures are what the wish collections hold now.
/// </summary>
public sealed record DiscoveryStatsDto
{
    /// <summary>Requests are on, or some were made while they were.</summary>
    public bool RequestsShown { get; init; }

    /// <summary>Wish collections hold titles of the provider: wishes are always on, the figures show when there are some.</summary>
    public bool WishesShown { get; init; }

    public int TotalRequests { get; init; }

    /// <summary>One entry per status that has requests, the most frequent first.</summary>
    public IReadOnlyList<DiscoveryStatusCountDto> RequestsByStatus { get; init; } = [];

    public int MovieRequests { get; init; }
    public int SerieRequests { get; init; }
    public int AlbumRequests { get; init; }

    /// <summary>Requests for a whole artist. The albums each one brought are not counted apart.</summary>
    public int ArtistRequests { get; init; }

    /// <summary>Artists whose new releases are asked for now, whatever the period.</summary>
    public int FollowedArtists { get; init; }

    /// <summary>Requests whose title reached the catalog.</summary>
    public int AvailableRequests { get; init; }

    /// <summary>Accepted requests a service (Radarr, Sonarr) took in charge.</summary>
    public int AutomaticRequests { get; init; }

    /// <summary>Accepted requests left to an administrator.</summary>
    public int ManualRequests { get; init; }

    /// <summary>Mean time between a request and its title reaching the catalog. Null when none did.</summary>
    public double? AverageHoursToAvailable { get; init; }

    /// <summary>Requests per day, or per month when the period is longer than a quarter. Oldest first.</summary>
    public IReadOnlyList<DiscoveryStatsPointDto> RequestsOverTime { get; init; } = [];

    /// <summary>The accounts that asked the most. Empty for the figures of one account.</summary>
    public IReadOnlyList<DiscoveryRequesterCountDto> TopRequesters { get; init; } = [];

    /// <summary>
    /// Titles the server does not have, by the number of accounts that keep them in their
    /// wish collections or asked for them. Empty for the figures of one account.
    /// </summary>
    public IReadOnlyList<DiscoveryWantedTitleDto> MostWanted { get; init; } = [];

    /// <summary>
    /// Titles of the provider in wish collections. For the whole server, a title kept by several
    /// accounts counts once.
    /// </summary>
    public int WishTitles { get; init; }

    /// <summary>The ones among them the server now has.</summary>
    public int WishesInCatalog { get; init; }
}

public sealed record DiscoveryStatusCountDto(MediaRequestStatus Status, int Count);

public sealed record DiscoveryStatsPointDto(DateOnly Date, int Count);

public sealed record DiscoveryRequesterCountDto(Guid UserId, string Name, int Count);

public sealed record DiscoveryWantedTitleDto
{
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }

    /// <summary>Accounts that keep the title in a wish collection or asked for it.</summary>
    public required int UserCount { get; init; }
}
