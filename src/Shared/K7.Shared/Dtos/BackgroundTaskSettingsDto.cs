using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos;

public sealed record BackgroundTaskSettingsDto
{
    /// <summary>Tasks running at once, whatever their lane. Kept while <see cref="IsPaused"/> is set.</summary>
    public required int WorkerCount { get; init; }

    /// <summary>No task starts, whatever the other limits.</summary>
    public bool IsPaused { get; init; }

    /// <summary>
    /// One entry per lane, always the full fixed set, so the admin form is a stable grid instead of a
    /// list discovered from whatever happens to sit in the database.
    /// </summary>
    public required IReadOnlyList<LaneLimitDto> Lanes { get; init; }

    /// <summary>
    /// Logical external providers on the Metadata lane. Concurrency is fixed and not editable.
    /// </summary>
    public required IReadOnlyList<MetadataProviderStatsDto> MetadataProviders { get; init; }
}

public sealed record MetadataProviderStatsDto
{
    public required string Provider { get; init; }

    /// <summary>Fixed parallelism, the same for every provider.</summary>
    public required int Limit { get; init; }

    public required int ActiveCount { get; init; }

    public required int PendingCount { get; init; }

    /// <summary>
    /// When set, this provider returned HTTP 429 and Metadata admission skips it until this instant (UTC).
    /// </summary>
    public DateTimeOffset? CooldownUntil { get; init; }
}

public sealed record LaneLimitDto
{
    public required BackgroundTaskLane Lane { get; init; }

    /// <summary>Configured parallelism. Zero pauses the lane.</summary>
    public required int Limit { get; init; }

    /// <summary>Tasks currently running in this lane. Read-only.</summary>
    public required int ActiveCount { get; init; }

    /// <summary>Tasks waiting in this lane. Read-only.</summary>
    public required int PendingCount { get; init; }
}

public sealed record UpdateBackgroundTaskSettingsRequest
{
    public int? WorkerCount { get; init; }
    public bool? IsPaused { get; init; }
    public Dictionary<BackgroundTaskLane, int>? LaneLimits { get; init; }
}
