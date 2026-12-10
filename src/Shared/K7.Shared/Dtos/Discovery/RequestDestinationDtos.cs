using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// Where the requests of one library are sent: a service of the settings, a root folder and a
/// quality profile as that service lists them, the metadata profile of a Lidarr and the series
/// type of a Sonarr.
/// </summary>
public sealed record LibraryDestinationDto
{
    public required Guid LibraryId { get; init; }

    /// <summary>Id of a <see cref="MediaServiceDto"/>.</summary>
    public string ServiceId { get; init; } = "";

    /// <summary>One of the root folders the service lists, as it names it.</summary>
    public string RootFolderPath { get; init; } = "";

    public int QualityProfileId { get; init; }

    /// <summary>The name of the profile when it was chosen, shown when the service does not answer.</summary>
    public string? QualityProfileName { get; init; }

    /// <summary>For a kind of service that has metadata profiles (<see cref="MediaServiceKinds.NeedsMetadataProfile"/>).</summary>
    public int? MetadataProfileId { get; init; }

    /// <summary>For Sonarr: one of <see cref="SonarrSeriesTypes"/>.</summary>
    public string? SeriesType { get; init; }

    /// <summary>The library a request goes to when it names none. One per type.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>One library of the server, with where its requests go.</summary>
public sealed record AdminDestinationLibraryDto
{
    public required Guid LibraryId { get; init; }
    public required string Title { get; init; }
    public required LibraryMediaType MediaType { get; init; }

    /// <summary>A library of another server: its files are not under this server, it cannot be linked.</summary>
    public bool IsFederated { get; init; }

    /// <summary>Null while the library is not linked: it is not offered when asking.</summary>
    public LibraryDestinationDto? Destination { get; init; }
}

/// <summary>What the destination settings of the administrator show: every library, and the services without their keys.</summary>
public sealed record AdminRequestDestinationsDto
{
    public IReadOnlyList<AdminDestinationLibraryDto> Libraries { get; init; } = [];
    public IReadOnlyList<MediaServiceDto> Services { get; init; } = [];
}

/// <summary>Every destination of one type of library: the ones not listed are removed.</summary>
public sealed record UpdateLibraryDestinationsRequest
{
    public List<LibraryDestinationDto> Destinations { get; init; } = [];
}

/// <summary>Bounds of a destination.</summary>
public static class LibraryDestinationRules
{
    public const int MaxRootFolderLength = 1024;
    public const int MaxProfileNameLength = 200;

    /// <summary>The kind of title a type of library holds, to know which services can fill it.</summary>
    public static MediaType MediaTypeOf(LibraryMediaType libraryType) => libraryType switch
    {
        LibraryMediaType.Serie => MediaType.Serie,
        LibraryMediaType.Music => MediaType.MusicAlbum,
        _ => MediaType.Movie
    };

    /// <summary>The type of library a kind of title goes to. Null for a kind requests do not cover.</summary>
    public static LibraryMediaType? LibraryTypeOf(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => LibraryMediaType.Movie,
        MediaType.Serie => LibraryMediaType.Serie,
        MediaType.MusicAlbum or MediaType.MusicArtist => LibraryMediaType.Music,
        _ => null
    };

    /// <summary>The service can fill a library of that type.</summary>
    public static bool Fits(MediaServiceDto service, LibraryMediaType libraryType) =>
        MediaServiceKinds.Supports(service.Kind, MediaTypeOf(libraryType));
}

/// <summary>
/// A library a request may go to, as the requester sees it. Several: the requester chooses,
/// the default one preselected. One with <see cref="LockedReason"/>: the title already has a
/// library (a series of the catalog, an artist the server has), and goes there.
/// </summary>
public sealed record RequestDestinationDto
{
    public Guid LibraryId { get; init; }
    public string Title { get; init; } = string.Empty;
    public bool IsDefault { get; init; }

    /// <summary>Among <see cref="RequestDestinationLocks"/>. Null when the requester may choose.</summary>
    public string? LockedReason { get; init; }
}

/// <summary>Why a title goes to the library it already has.</summary>
public static class RequestDestinationLocks
{
    /// <summary>The series is in the catalog: its other seasons go to the same library.</summary>
    public const string SerieInCatalog = "SerieInCatalog";

    /// <summary>The server has albums of the artist: its other albums go to the same library.</summary>
    public const string ArtistInCatalog = "ArtistInCatalog";

    /// <summary>The library preselected among <paramref name="destinations"/>: the locked one, else the default, else the first.</summary>
    public static Guid? Preselected(IReadOnlyList<RequestDestinationDto> destinations) =>
        destinations.FirstOrDefault(d => d.LockedReason is not null)?.LibraryId
        ?? destinations.FirstOrDefault(d => d.IsDefault)?.LibraryId
        ?? destinations.FirstOrDefault()?.LibraryId;
}

/// <summary>
/// The quality profiles a requester with <see cref="MediaRequestRights.ProfileChoice"/> may
/// choose for a library: the ones its service lists, the one of the library preselected.
/// </summary>
public sealed record DestinationProfilesDto
{
    /// <summary>False when the service did not answer: the request keeps the profile of the library.</summary>
    public bool Success { get; init; }

    public IReadOnlyList<ArrQualityProfileDto> Profiles { get; init; } = [];

    /// <summary>The profile of the library.</summary>
    public int DefaultProfileId { get; init; }
}

/// <summary>How a request names where it goes: "library - profile".</summary>
public static class RequestDestinationLabel
{
    /// <summary>Null when the request has no library (handled by hand, or asked before destinations).</summary>
    public static string? Of(MediaRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(request.DestinationLibraryTitle))
            return null;

        return string.IsNullOrWhiteSpace(request.QualityProfileName)
            ? request.DestinationLibraryTitle
            : $"{request.DestinationLibraryTitle} - {request.QualityProfileName}";
    }
}
