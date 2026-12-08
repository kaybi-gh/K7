using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Collections;

/// <summary>
/// One entry of a collection: a media of the catalog, or, in a wish collection, a title of the
/// metadata provider the server does not have. When that title reaches the catalog the entry
/// keeps its place and points to the media; its provider reference stays, so the title is still
/// known once (and announced once) whatever the catalog does later.
/// </summary>
public class CollectionItem : BaseEntity
{
    public Guid CollectionId { get; set; }
    public Collection Collection { get; set; } = null!;

    /// <summary>The media of the catalog. Null while the entry is a title the server does not have.</summary>
    public Guid? MediaId { get; set; }
    public BaseMedia? Media { get; set; }

    public int Order { get; set; }

    /// <summary>When the entry was added. Unknown for entries older than wish collections.</summary>
    public DateTimeOffset? AddedAt { get; set; }

    /// <summary>The metadata provider that names the title (<c>tmdb</c>, <c>musicbrainz</c>), for an entry of a wish collection.</summary>
    public string? ProviderName { get; set; }

    /// <summary>The identifier of the title at <see cref="ProviderName"/>.</summary>
    public string? ExternalId { get; set; }

    /// <summary>
    /// <see cref="MediaType.Movie"/>, <see cref="MediaType.Serie"/>, <see cref="MediaType.MusicAlbum"/>
    /// or <see cref="MediaType.MusicArtist"/>: the same number can be a movie and a show.
    /// </summary>
    public MediaType? ExternalMediaType { get; set; }

    // Kept on the row so the collection shows without a call to the provider.
    public string? ExternalTitle { get; set; }
    public int? ExternalYear { get; set; }
    public string? ExternalPosterUrl { get; set; }

    /// <summary>The artist of an album.</summary>
    public string? ExternalSubtitle { get; set; }

    /// <summary>
    /// When the notification rules were told the title reached the catalog. It is told once: a
    /// title that leaves the catalog and comes back says nothing more.
    /// </summary>
    public DateTimeOffset? AnnouncedAt { get; set; }
}
