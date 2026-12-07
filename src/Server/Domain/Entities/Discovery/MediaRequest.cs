using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>A user asking for a movie or a series the server does not have.</summary>
public class MediaRequest : BaseAuditableEntity
{
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary><see cref="MediaType.Movie"/> or <see cref="MediaType.Serie"/>.</summary>
    public required MediaType MediaType { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    public required string Title { get; set; }
    public int? ReleaseYear { get; set; }
    public string? PosterUrl { get; set; }

    public MediaRequestStatus Status { get; set; } = MediaRequestStatus.Pending;
    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public string? DeclineReason { get; set; }
    public string? FailureReason { get; set; }

    /// <summary>Name of the service the request was handed to. Null when an administrator handles it.</summary>
    public string? FulfillerName { get; set; }

    /// <summary>Identifier of the title at that service.</summary>
    public string? FulfillerReference { get; set; }

    public DateTimeOffset? AvailableAt { get; set; }

    /// <summary>The title is neither in the catalog nor refused: the request still blocks a new one.</summary>
    public bool IsOpen => Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;
}
