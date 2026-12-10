using K7.Server.Domain.Entities.Users;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// One account waiting for a request: its author, or an account that added its voice to it
/// ("I want it too") while it was pending. Each one counts the request against its own quota
/// from <see cref="JoinedAt"/> and hears when the title arrives.
/// </summary>
public class MediaRequestParticipant
{
    public required Guid RequestId { get; set; }
    public MediaRequest Request { get; set; } = null!;

    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>When the account asked: the date its quota counts from.</summary>
    public DateTimeOffset JoinedAt { get; set; }
}
