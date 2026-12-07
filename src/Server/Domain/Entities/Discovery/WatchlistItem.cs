using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// A movie or a series a user wants to watch. It is identified at the metadata provider, so it
/// can be kept before the server has the title.
/// </summary>
public class WatchlistItem : BaseAuditableEntity
{
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary><see cref="MediaType.Movie"/> or <see cref="MediaType.Serie"/>.</summary>
    public required MediaType MediaType { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    // Kept on the row so the list shows without a call to the provider.
    public required string Title { get; set; }
    public int? ReleaseYear { get; set; }
    public string? PosterUrl { get; set; }

    public DateTimeOffset AddedAt { get; set; }
}
