namespace K7.Server.Domain.Models;

/// <summary>
/// One provider release proposed for a local album folder.
/// </summary>
public sealed record MusicAlbumCandidate
{
    /// <summary>Provider id stored on the album (MusicBrainz release-group id).</summary>
    public required string ExternalId { get; init; }

    /// <summary>Concrete release (edition) id, used to fetch the tracklist.</summary>
    public string? ReleaseId { get; init; }

    public string? Title { get; init; }
    public string? ArtistName { get; init; }
    public string? ArtistExternalId { get; init; }
    public int? Year { get; init; }
    public int? TrackCount { get; init; }
    public int? DiscCount { get; init; }

    /// <summary>Tracklist of <see cref="ReleaseId"/>. Null until fetched.</summary>
    public IReadOnlyList<MusicAlbumCandidateTrack>? Tracks { get; init; }
}

public sealed record MusicAlbumCandidateTrack
{
    public string? Title { get; init; }
    public int? DiscNumber { get; init; }
    public int? TrackNumber { get; init; }
    public TimeSpan? Duration { get; init; }
}

/// <summary>
/// One album search sent to a provider.
/// </summary>
public sealed record MusicAlbumSearchQuery
{
    public string? Album { get; init; }
    public string? Artist { get; init; }

    /// <summary>Provider artist id. Wins over <see cref="Artist"/> when set.</summary>
    public string? ArtistExternalId { get; init; }

    /// <summary>True for an exact phrase search, false for a tolerant term search.</summary>
    public bool Exact { get; init; } = true;
}
