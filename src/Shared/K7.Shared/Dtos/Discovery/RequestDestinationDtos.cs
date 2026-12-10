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

    /// <summary>The service can fill a library of that type.</summary>
    public static bool Fits(MediaServiceDto service, LibraryMediaType libraryType) =>
        MediaServiceKinds.Supports(service.Kind, MediaTypeOf(libraryType));
}
