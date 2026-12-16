namespace K7.Shared.Dtos;

public sealed record MusicIntelligenceSettingsDto
{
    public const int DefaultAutoAnalysisDelayMinutes = 10;
    public const int MaxAutoAnalysisDelayMinutes = 1440;
    public const int MaxFullAnalysisIntervalDays = 365;

    public bool Enabled { get; init; }
    public string BaseUrl { get; init; } = string.Empty;
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>
    /// Enables AudioMuse Instant Playlist (chat / "Par description"). Requires a third-party LLM on AudioMuse.
    /// Defaults to false when absent from stored JSON.
    /// </summary>
    public bool InstantPlaylistEnabled { get; init; }

    /// <summary>
    /// Starts an AudioMuse analysis once music files stop arriving for <see cref="AutoAnalysisDelayMinutes"/>.
    /// Only the albums whose files changed since the last analysis are sent (OpenSubsonic "newest" list).
    /// On by default, also for stored settings saved before it existed.
    /// </summary>
    public bool AutoAnalysisEnabled { get; init; } = true;

    /// <summary>Quiet time after the last music file change before the analysis starts.</summary>
    public int AutoAnalysisDelayMinutes { get; init; } = DefaultAutoAnalysisDelayMinutes;

    /// <summary>Days between two analyses of the whole library. 0 turns it off.</summary>
    public int FullAnalysisIntervalDays { get; init; }
}
