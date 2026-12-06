using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Retrospectives;

/// <summary>
/// Public link to the retrospective of one user over one period. Only the link is stored:
/// the retrospective is computed when it is opened, so what the owner removes from their
/// history leaves the link too.
/// </summary>
public class RetrospectiveLink : BaseAuditableEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public required string TokenHash { get; set; }

    /// <summary>First day of the period.</summary>
    public DateOnly PeriodFrom { get; set; }

    /// <summary>Last day of the period, included.</summary>
    public DateOnly PeriodTo { get; set; }

    /// <summary>Time zone the days of the period are read in: the owner's when the link was made.</summary>
    public required string TimeZoneId { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int AccessCount { get; set; }
    public DateTimeOffset? LastAccessedAt { get; set; }

    public RetrospectiveLinkStatus GetStatus(DateTimeOffset utcNow)
    {
        if (RevokedAt is not null)
            return RetrospectiveLinkStatus.Revoked;

        return ExpiresAt is { } expiresAt && expiresAt <= utcNow
            ? RetrospectiveLinkStatus.Expired
            : RetrospectiveLinkStatus.Active;
    }
}
