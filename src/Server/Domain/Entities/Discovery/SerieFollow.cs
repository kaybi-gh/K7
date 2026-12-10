using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// A series that asks for its seasons on its own, one way per <see cref="Kind"/>. The follow
/// belongs to the series, not to the account that started it: a series has at most one follow
/// of each kind, and the requests it makes are in the name of <see cref="UserId"/>, outside
/// any quota. It waits for an administrator like a request, unless the server accepts the
/// requests of its author on its own.
/// </summary>
public class SerieFollow : BaseAuditableEntity
{
    /// <summary>The account that started it.</summary>
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public required SerieFollowKind Kind { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    /// <summary>The name of the series when the follow started, so a list reads without the provider.</summary>
    public required string Title { get; set; }
    public string? PosterUrl { get; set; }

    /// <summary>Accepted: it asks for seasons. A follow that waits asks for nothing.</summary>
    public bool IsActive { get; set; }

    /// <summary>When it was accepted. Seasons the provider dated before this day are not its business.</summary>
    public DateTimeOffset? ActivatedAt { get; set; }

    /// <summary>The request it was started with. Accepting the request accepts it; refusing the request drops it.</summary>
    public Guid? RequestId { get; set; }
    public MediaRequest? Request { get; set; }

    /// <summary>
    /// The library the seasons it asks for go to. Null: the one of the request it was started
    /// with, else the default one.
    /// </summary>
    public Guid? DestinationLibraryId { get; set; }
    public Library? DestinationLibrary { get; set; }
}
