using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos;

/// <summary>What the signed-in user can do with retrospectives on this server.</summary>
public sealed record RetrospectiveAvailabilityDto
{
    /// <summary>False when the server keeps retrospectives off, or the user may not see stats.</summary>
    public bool Enabled { get; init; }

    public bool PublicLinksEnabled { get; init; }

    /// <summary>Years with at least one play, most recent first.</summary>
    public IReadOnlyList<int> Years { get; init; } = [];

    /// <summary>Time zone the server holds for the user. Null until a client reported one.</summary>
    public string? TimeZoneId { get; init; }
}

public sealed record RetrospectiveLinkDto
{
    public Guid Id { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public string TimeZoneId { get; init; } = "UTC";
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public RetrospectiveLinkStatus Status { get; init; }
    public int AccessCount { get; init; }
    public DateTimeOffset? LastAccessedAt { get; init; }

    /// <summary>Whose link this is. Null from a server older than the paged list.</summary>
    public Guid? OwnerId { get; init; }

    /// <summary>Name of the owner. Only filled on the administration list.</summary>
    public string? OwnerDisplayName { get; init; }
}

/// <summary>A link that was just made. The token is shown once: only its hash is kept.</summary>
public sealed record RetrospectiveLinkCreatedDto
{
    public Guid Id { get; init; }
    public required string Token { get; init; }
}

public sealed record CreateRetrospectiveLinkRequest
{
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public string? TimeZoneId { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}

public sealed record OpenRetrospectiveLinkRequest(string Token);

public sealed record UpdateTimeZoneRequest(string TimeZoneId);
