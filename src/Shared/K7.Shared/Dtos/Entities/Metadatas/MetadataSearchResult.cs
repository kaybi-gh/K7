namespace K7.Shared.Dtos.Entities.Metadatas;

public sealed record MetadataSearchResult
{
    public string Provider { get; init; } = string.Empty;
    public string ExternalId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public int? Year { get; init; }
    public string? PosterUrl { get; init; }
    public string? Overview { get; init; }
    /// <summary>Optional provider popularity used to break ties between weak title matches.</summary>
    public double? Popularity { get; init; }

    /// <summary>Music album: the concrete release (edition) the search returned for this album.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>Music album: album title alone (<see cref="Title"/> also carries the artist).</summary>
    public string? ReleaseTitle { get; init; }

    /// <summary>Music album: artist credit of the release.</summary>
    public string? ArtistName { get; init; }

    /// <summary>Music album: number of tracks of <see cref="ReleaseId"/>.</summary>
    public int? TrackCount { get; init; }

    /// <summary>
    /// Music album: how well <see cref="ReleaseId"/> matches the files of the album being
    /// re-identified (names, track titles, durations, track count), from 0 to 1. Null when not scored.
    /// </summary>
    public double? MatchScore { get; init; }
}
