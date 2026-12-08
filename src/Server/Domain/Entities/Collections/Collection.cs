using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;

namespace K7.Server.Domain.Entities.Collections;

public class Collection : BaseAuditableEntity
{
    /// <summary>The title a default wish collection gets. Clients show it in their own language while it is kept.</summary>
    public const string DefaultWishesTitle = "My wishes";

    public required string Title { get; set; }
    public string? Description { get; set; }
    public bool IsPublic { get; set; }
    public VisibilityScope VisibilityScope { get; set; } = VisibilityScope.Nobody;
    public MediaType? MediaType { get; set; }
    public Guid? LibraryGroupId { get; set; }
    public LibraryGroup? LibraryGroup { get; set; }
    public RuleGroup? RuleFilter { get; set; }
    public int? Limit { get; set; }
    public DynamicPlaylistOrderBy OrderBy { get; set; } = DynamicPlaylistOrderBy.DateAdded;
    public bool OrderDescending { get; set; } = true;
    public DateTimeOffset? LastEvaluatedAt { get; set; }

    /// <summary>
    /// A wish collection may hold titles the server does not have. It is always private: nothing
    /// that shares a collection knows what to do with a title outside the catalog.
    /// </summary>
    public CollectionKind Kind { get; set; } = CollectionKind.Standard;

    /// <summary>
    /// The wish collection the one-click "my wishes" actions use. An account has one at most; it
    /// cannot be deleted while it is the default.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>Left out of the lists of collections of its owner, who can show it again.</summary>
    public bool IsHidden { get; set; }

    public Guid? UserId { get; set; }
    public User? User { get; set; }

    public MetadataPicture? CoverPicture { get; set; }

    public IList<CollectionItem> Items { get; set; } = [];
}
