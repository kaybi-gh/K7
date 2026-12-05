namespace K7.Shared.Dtos;

/// <summary>Lyrics of a music track. Both are null when none are known.</summary>
public sealed record TrackLyricsDto
{
    public string? Lyrics { get; init; }

    /// <summary>Time-stamped lyrics in LRC format.</summary>
    public string? LyricsLrc { get; init; }
}
