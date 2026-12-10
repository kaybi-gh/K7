using K7.Server.Domain.Common;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// Where the requests that go to one library are sent: the service that fetches the titles,
/// the root folder and the quality profile it adds them with. A library has at most one, and
/// a library without one is not offered when asking. The values are the ones the service
/// listed when the administrator chose them: the root folder is never derived from the path
/// K7 reads the library from, which the service may see under another name.
/// </summary>
public class LibraryRequestDestination : BaseAuditableEntity
{
    public required Guid LibraryId { get; set; }
    public Library Library { get; set; } = null!;

    /// <summary>A copy of the type of the library, so one default per type can be enforced by an index.</summary>
    public required LibraryMediaType MediaType { get; set; }

    /// <summary>Id of the service in the settings. No foreign key: the services live in the settings.</summary>
    public required string ServiceId { get; set; }

    /// <summary>A root folder as the service lists it.</summary>
    public required string RootFolderPath { get; set; }

    /// <summary>The quality profile a title is added with, unless the request chose another.</summary>
    public required int QualityProfileId { get; set; }

    /// <summary>The name of that profile when it was chosen, shown when the service does not answer.</summary>
    public string? QualityProfileName { get; set; }

    /// <summary>For a service that has metadata profiles (Lidarr).</summary>
    public int? MetadataProfileId { get; set; }

    /// <summary>For Sonarr: <c>standard</c>, <c>anime</c> or <c>daily</c>. The requester never chooses it.</summary>
    public string? SeriesType { get; set; }

    /// <summary>The library chosen when a request names none. One per type.</summary>
    public bool IsDefault { get; set; }
}
