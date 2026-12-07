using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Shared.Dtos.Discovery;

/// <summary>What the watchlist, discovery and media request features are allowed to do on this server.</summary>
public sealed record DiscoverySettingsDto
{
    public bool WatchlistEnabled { get; init; } = true;
    public bool DiscoverEnabled { get; init; } = true;
    public bool RequestsEnabled { get; init; }

    /// <summary>When false, a request waits for an administrator.</summary>
    public bool AutoApproveRequests { get; init; }

    /// <summary>Movies one user may request in <see cref="MovieQuotaDays"/> days. 0 means no limit.</summary>
    public int MovieQuotaLimit { get; init; }
    public int MovieQuotaDays { get; init; } = 7;

    /// <summary>Series one user may request in <see cref="SerieQuotaDays"/> days. 0 means no limit.</summary>
    public int SerieQuotaLimit { get; init; }
    public int SerieQuotaDays { get; init; } = 7;

    /// <summary>The services that can fetch a title, each set up once.</summary>
    public List<MediaServiceDto> Services { get; init; } = [];

    /// <summary>Which service receives the approved movie requests, and how.</summary>
    public MediaServiceRouteDto MovieRoute { get; init; } = new();

    /// <summary>Which service receives the approved series requests, and how.</summary>
    public MediaServiceRouteDto SerieRoute { get; init; } = new();

    /// <summary>How long a list read at the provider is kept, in hours. One of <see cref="DiscoveryCacheRules.Choices"/>.</summary>
    public int CatalogCacheHours { get; init; } = DiscoveryCacheRules.DefaultHours;
}

public static class DiscoveryCacheRules
{
    public const int DefaultHours = 12;

    /// <summary>From one hour to one week.</summary>
    public static IReadOnlyList<int> Choices { get; } = [1, 6, 12, 24, 72, 168];

    /// <summary>A duration that is not one of the choices counts as the default.</summary>
    public static int Normalize(int hours) => Choices.Contains(hours) ? hours : DefaultHours;
}

/// <summary>Connection to one service that fetches titles, such as a Radarr or a Sonarr instance.</summary>
public sealed record MediaServiceDto
{
    /// <summary>Short stable name, stored on the requests the service took. See <see cref="MediaServiceKinds.NewId"/>.</summary>
    public string Id { get; init; } = "";

    /// <summary>One of <see cref="MediaServiceKinds"/>.</summary>
    public string Kind { get; init; } = "";

    /// <summary>What the administrator calls it.</summary>
    public string Name { get; init; } = "";
    public string BaseUrl { get; init; } = "";
    public string ApiKey { get; init; } = "";
}

/// <summary>The service one kind of title is sent to, with what the service needs for that kind.</summary>
public sealed record MediaServiceRouteDto
{
    /// <summary>Id of a <see cref="MediaServiceDto"/>. Null or empty: nothing is sent, an administrator adds the title.</summary>
    public string? ServiceId { get; init; }
    public int QualityProfileId { get; init; }
    public string RootFolderPath { get; init; } = "";
}

/// <summary>The kinds of service K7 can hand a request to.</summary>
public static class MediaServiceKinds
{
    public const string Radarr = "radarr";
    public const string Sonarr = "sonarr";
    public const int MaxIdLength = 50;
    public const int MaxNameLength = 100;

    public static IReadOnlyList<string> All { get; } = [Radarr, Sonarr];

    /// <summary>The kinds of title a kind of service can fetch.</summary>
    public static bool Supports(string? kind, MediaType mediaType) => kind switch
    {
        Radarr => mediaType == MediaType.Movie,
        Sonarr => mediaType == MediaType.Serie,
        _ => false
    };

    /// <summary>Product name, shown as is.</summary>
    public static string DisplayName(string? kind) => kind switch
    {
        Radarr => "Radarr",
        Sonarr => "Sonarr",
        _ => kind ?? ""
    };

    /// <summary>Example address of a fresh install.</summary>
    public static string ExampleUrl(string? kind) => kind switch
    {
        Radarr => "http://radarr:7878",
        Sonarr => "http://sonarr:8989",
        _ => ""
    };

    /// <summary>An id no service of <paramref name="existing"/> has: the kind, then the kind and a number.</summary>
    public static string NewId(string kind, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(kind))
            return kind;

        for (var i = 2; ; i++)
        {
            var id = $"{kind}-{i}";
            if (!taken.Contains(id))
                return id;
        }
    }

    /// <summary>Lower-case letters, digits and dashes, short enough to be stored on a request.</summary>
    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id)
        && id.Length <= MaxIdLength
        && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}

/// <summary>What the signed-in account may use, server settings and its own restrictions combined.</summary>
public sealed record DiscoveryAvailabilityDto
{
    public bool WatchlistEnabled { get; init; }
    public bool DiscoverEnabled { get; init; }
    public bool RequestsEnabled { get; init; }
}

/// <summary>A movie or a series as the metadata provider lists it, in the catalog or not.</summary>
public record ExternalTitleDto
{
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }
    public string? BackdropUrl { get; init; }
    public string? Overview { get; init; }

    /// <summary>Provider rating, from 0 to 10.</summary>
    public double? Rating { get; init; }

    /// <summary>The catalog media of this title, when the server has it and the account may open it.</summary>
    public Guid? CatalogMediaId { get; init; }

    public bool InWatchlist { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }
}

public sealed record ExternalTitleDetailsDto : ExternalTitleDto
{
    public IReadOnlyList<string> Genres { get; init; } = [];
    public string? ContentRating { get; init; }
    public int? RuntimeMinutes { get; init; }
    public string? Tagline { get; init; }

    /// <summary>Trailers and teasers of the provider, to watch before the server has the title.</summary>
    public IReadOnlyList<TrailerDto> Trailers { get; init; } = [];
    public MediaRequestDto? Request { get; init; }

    /// <summary>The account may send a request for this title now.</summary>
    public bool CanRequest { get; init; }

    /// <summary>Requests left in the current quota period. Null when there is no limit.</summary>
    public int? QuotaRemaining { get; init; }
}

/// <summary>One carousel of the discovery page: titles that share one reason to be proposed.</summary>
public sealed record DiscoveryRowDto
{
    /// <summary>One of <see cref="DiscoveryRowKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>What the reason is about: a title the account watched, a person, a genre.</summary>
    public string? Subject { get; init; }

    public IReadOnlyList<ExternalTitleDto> Items { get; init; } = [];
}

public static class DiscoveryRowKinds
{
    public const string BecauseYouWatched = "BecauseYouWatched";
    public const string MoreFromPerson = "MoreFromPerson";
    public const string BecauseYouLike = "BecauseYouLike";
    public const string Trending = "Trending";
    public const string Upcoming = "Upcoming";
    public const string Trakt = "Trakt";
}

/// <summary>What the Browse view of Discover asks: one kind of title, narrowed and ordered.</summary>
public sealed record ExternalBrowseRequest
{
    /// <summary>Movies or series. The provider keeps two lists, with their own genres.</summary>
    public MediaType MediaType { get; init; } = MediaType.Movie;

    /// <summary>Identifier of a genre of the provider, from the genres of the same kind of title.</summary>
    public string? GenreId { get; init; }

    public ExternalBrowsePeriod Period { get; init; }

    /// <summary>Year of release. Null for every year.</summary>
    public int? Year { get; init; }

    public ExternalBrowseSort Sort { get; init; }

    /// <summary>Highest first when true, which is what a visitor expects by default.</summary>
    public bool Descending { get; init; } = true;

    /// <summary>From 1.</summary>
    public int Page { get; init; } = 1;
}

public enum ExternalBrowsePeriod
{
    Any = 0,
    Upcoming = 1,
    Released = 2
}

public enum ExternalBrowseSort
{
    Popularity = 0,
    Rating = 1,
    ReleaseDate = 2
}

public static class ExternalBrowseRules
{
    /// <summary>The provider does not serve pages after this one.</summary>
    public const int MaxPage = 500;

    public const int MinYear = 1900;

    /// <summary>The last year the year filter offers, counted from the current one.</summary>
    public const int YearsAhead = 2;
}

/// <summary>One page of the Browse view.</summary>
public sealed record ExternalBrowsePageDto
{
    public IReadOnlyList<ExternalTitleDto> Items { get; init; } = [];
    public int Page { get; init; } = 1;

    /// <summary>The provider has a page after this one.</summary>
    public bool HasMore { get; init; }

    /// <summary>Titles of the provider page left out for this account: restricted, or hidden by its choices.</summary>
    public int Hidden { get; init; }
}

public sealed record ExternalGenreDto
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>
/// Which rows the Discover page shows, in the order they are listed, and which titles its
/// suggestions and its Browse view keep.
/// </summary>
public sealed class DiscoveryPreferencesDto
{
    public List<DiscoveryRowPreferenceDto> Rows { get; set; } = [];

    /// <summary>
    /// Original languages (ISO 639-1) the suggestions and the Browse view keep. Empty for every
    /// language. The search and the rows about a person are not narrowed.
    /// </summary>
    public List<string> Languages { get; set; } = [];

    /// <summary>
    /// Country (ISO 3166-1) whose release dates say whether a movie is out or upcoming. Null for
    /// the first release anywhere.
    /// </summary>
    public string? Region { get; set; }

    /// <summary>Leaves the titles the server has out of the Browse view. The rows never show them.</summary>
    public bool HideAvailable { get; set; }

    /// <summary>Leaves the titles someone already requested out of the rows and of the Browse view.</summary>
    public bool HideRequested { get; set; }
}

public sealed class DiscoveryRowPreferenceDto
{
    /// <summary>One of <see cref="DiscoveryRowKinds"/>.</summary>
    public string Kind { get; set; } = "";

    public bool Enabled { get; set; } = true;
}

public static class DiscoveryPreferencesRules
{
    /// <summary>Every kind of row, in the order the page shows them when nothing was chosen.</summary>
    public static IReadOnlyList<string> Kinds { get; } =
    [
        DiscoveryRowKinds.BecauseYouWatched,
        DiscoveryRowKinds.MoreFromPerson,
        DiscoveryRowKinds.BecauseYouLike,
        DiscoveryRowKinds.Trending,
        DiscoveryRowKinds.Upcoming,
        DiscoveryRowKinds.Trakt
    ];

    /// <summary>
    /// The same choices with every kind listed once: an unknown kind is dropped, and a kind the
    /// choices do not name (one added since they were saved) comes last, shown.
    /// </summary>
    public const int MaxLanguages = 30;

    public static DiscoveryPreferencesDto Normalize(DiscoveryPreferencesDto? preferences)
    {
        var rows = new List<DiscoveryRowPreferenceDto>(Kinds.Count);
        foreach (var row in preferences?.Rows ?? [])
        {
            if (row is not null && Kinds.Contains(row.Kind) && rows.All(r => r.Kind != row.Kind))
                rows.Add(new DiscoveryRowPreferenceDto { Kind = row.Kind, Enabled = row.Enabled });
        }

        foreach (var kind in Kinds)
        {
            if (rows.All(r => r.Kind != kind))
                rows.Add(new DiscoveryRowPreferenceDto { Kind = kind });
        }

        return new DiscoveryPreferencesDto
        {
            Rows = rows,
            Languages = NormalizeLanguages(preferences?.Languages),
            Region = NormalizeRegion(preferences?.Region),
            HideAvailable = preferences?.HideAvailable ?? false,
            HideRequested = preferences?.HideRequested ?? false
        };
    }

    /// <summary>True when the choices show every kind in the built-in order and narrow nothing.</summary>
    public static bool IsBuiltIn(DiscoveryPreferencesDto? preferences)
    {
        var normalized = Normalize(preferences);
        return normalized.Rows.All(r => r.Enabled)
            && normalized.Rows.Select(r => r.Kind).SequenceEqual(Kinds)
            && normalized.Languages.Count == 0
            && normalized.Region is null
            && !normalized.HideAvailable
            && !normalized.HideRequested;
    }

    /// <summary>Two or three letter codes in lower case, each once. Anything else is dropped.</summary>
    public static List<string> NormalizeLanguages(IEnumerable<string>? languages) =>
        (languages ?? [])
            .Where(l => l is not null)
            .Select(l => l.Trim().ToLowerInvariant())
            .Where(l => l.Length is 2 or 3 && l.All(c => c is >= 'a' and <= 'z'))
            .Distinct()
            .Take(MaxLanguages)
            .ToList();

    /// <summary>A two letter code in upper case, or null.</summary>
    public static string? NormalizeRegion(string? region)
    {
        var code = region?.Trim().ToUpperInvariant();
        return code is { Length: 2 } && code.All(c => c is >= 'A' and <= 'Z') ? code : null;
    }
}

public sealed record MediaRequestDto
{
    public required Guid Id { get; init; }
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }
    public required MediaRequestStatus Status { get; init; }
    public required Guid RequestedByUserId { get; init; }
    public string? RequestedByName { get; init; }
    public required DateTimeOffset Created { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public string? DeclineReason { get; init; }
    public string? FailureReason { get; init; }

    /// <summary>Name of the service the request was handed to, when there is one.</summary>
    public string? Fulfiller { get; init; }

    public Guid? CatalogMediaId { get; init; }
    public MediaRequestProgressDto? Progress { get; init; }
}

public sealed record MediaRequestProgressDto
{
    /// <summary>One of <see cref="MediaRequestProgressStates"/>.</summary>
    public required string State { get; init; }

    /// <summary>From 0 to 100. Null when the service gives no figure.</summary>
    public double? Percent { get; init; }

    public DateTimeOffset? EstimatedCompletion { get; init; }
}

public static class MediaRequestProgressStates
{
    public const string Searching = "Searching";
    public const string Downloading = "Downloading";
    public const string Importing = "Importing";
    public const string Imported = "Imported";
}

public sealed record WatchlistItemDto
{
    public required Guid Id { get; init; }
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }
    public required DateTimeOffset AddedAt { get; init; }
    public Guid? CatalogMediaId { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }
}

/// <summary>Everything an administrator needs to decide what to add to the server.</summary>
public sealed record AdminMediaRequestsDto
{
    public IReadOnlyList<MediaRequestDto> Requests { get; init; } = [];

    /// <summary>Titles kept in watchlists that the server does not have, most wanted first.</summary>
    public IReadOnlyList<WatchlistDemandDto> Demand { get; init; } = [];
}

public sealed record WatchlistDemandDto
{
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }
    public required int UserCount { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }
}

public sealed record DeclineMediaRequestRequest
{
    public string? Reason { get; init; }
}

/// <summary>What a Radarr or Sonarr instance offers, read with the address and key being edited.</summary>
public sealed record ArrConnectionRequest
{
    public string BaseUrl { get; init; } = "";
    public string ApiKey { get; init; } = "";
}

public sealed record ArrConnectionResultDto
{
    public required bool Success { get; init; }
    public string? Error { get; init; }
    public string? Version { get; init; }
    public IReadOnlyList<ArrQualityProfileDto> QualityProfiles { get; init; } = [];
    public IReadOnlyList<string> RootFolders { get; init; } = [];
}

public sealed record ArrQualityProfileDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>Why the server refused a request. Sent as the detail of the problem it answers with.</summary>
public static class MediaRequestErrorCodes
{
    public const string AlreadyInCatalog = "AlreadyInCatalog";
    public const string AlreadyRequested = "AlreadyRequested";
    public const string QuotaExceeded = "QuotaExceeded";
}
