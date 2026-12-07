using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// A movie, a series, an artist or an album a user wants. It is identified at the metadata provider, so it
/// can be kept before the server has the title.
/// </summary>
public class WatchlistItem : BaseAuditableEntity
{
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>
    /// <see cref="MediaType.Movie"/>, <see cref="MediaType.Serie"/>, <see cref="MediaType.MusicAlbum"/>
    /// or <see cref="MediaType.MusicArtist"/>.
    /// </summary>
    public required MediaType MediaType { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    // Kept on the row so the list shows without a call to the provider.
    public required string Title { get; set; }
    public int? ReleaseYear { get; set; }
    public string? PosterUrl { get; set; }

    /// <summary>The artist of an album.</summary>
    public string? Subtitle { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>
    /// When the notification rules were told the title reached the catalog. It is told once:
    /// a title that leaves the catalog and comes back says nothing more.
    /// </summary>
    public DateTimeOffset? AnnouncedAt { get; set; }
}
