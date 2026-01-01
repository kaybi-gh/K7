using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Rules;

namespace K7.Shared.Dtos.Entities.Collections;

public sealed record CollectionDto
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public bool IsPublic { get; init; }
    public VisibilityScope VisibilityScope { get; init; } = VisibilityScope.Nobody;
    public Guid? UserId { get; init; }
    public MediaType? MediaType { get; init; }
    public Guid? LibraryGroupId { get; init; }
    public bool IsDynamic { get; init; }

    /// <summary>A wish collection may hold titles the server does not have. It is always private.</summary>
    public CollectionKind Kind { get; init; }

    /// <summary>The wish collection the one-click "my wishes" actions use. It cannot be deleted.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Left out of the lists of collections of its owner until shown again.</summary>
    public bool IsHidden { get; init; }
    public RuleGroupDto? RuleFilter { get; init; }
    public int? Limit { get; init; }
    public DynamicPlaylistOrderBy OrderBy { get; init; }
    public bool OrderDescending { get; init; }
    public DateTimeOffset? LastEvaluatedAt { get; init; }
    public MetadataPictureDto? CoverPicture { get; init; }

    /// <summary>
    /// The pictures of the first entries, in their order: a picture of the catalog, or the poster
    /// of the provider for a title the server does not have.
    /// </summary>
    public IReadOnlyList<string> PreviewImageUrls { get; init; } = [];
    public int ItemCount { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset LastModified { get; init; }
}
