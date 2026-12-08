using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Shared.Dtos.Entities.Collections;

public sealed record LiteCollectionDto
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public bool IsPublic { get; init; }
    public VisibilityScope VisibilityScope { get; init; } = VisibilityScope.Nobody;
    public Guid? UserId { get; init; }
    public MediaType? MediaType { get; init; }
    public bool IsDynamic { get; init; }

    /// <summary>A wish collection may hold titles the server does not have. It is always private.</summary>
    public CollectionKind Kind { get; init; }

    /// <summary>The wish collection the one-click "my wishes" actions use. It cannot be deleted.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Left out of the lists of collections of its owner until shown again.</summary>
    public bool IsHidden { get; init; }
    public MetadataPictureDto? CoverPicture { get; init; }
    public IReadOnlyList<MetadataPictureDto> PreviewPictures { get; init; } = [];
    public int ItemCount { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset LastModified { get; init; }
}
