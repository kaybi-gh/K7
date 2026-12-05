namespace K7.Server.Domain.Models;

/// <summary>What identifies a track for an online lyrics lookup.</summary>
public sealed record LyricsSearchQuery
{
    public required string TrackName { get; init; }
    public required string ArtistName { get; init; }
    public string? AlbumName { get; init; }
    public TimeSpan? Duration { get; init; }
}

/// <summary>Lyrics returned by an online provider. Both texts are null for an instrumental track.</summary>
public sealed record ExternalLyrics
{
    public string? PlainLyrics { get; init; }

    /// <summary>Time-stamped lyrics in LRC format.</summary>
    public string? SyncedLyrics { get; init; }

    public bool Instrumental { get; init; }
}
