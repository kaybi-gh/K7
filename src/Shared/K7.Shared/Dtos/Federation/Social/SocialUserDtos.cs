using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Shared.Dtos.Federation.Social;

public sealed record SocialUserIdentityDto
{
    public required bool IsFederated { get; init; }
    public Guid? LocalUserId { get; init; }
    public Guid? PeerServerId { get; init; }
    public Guid? OriginUserId { get; init; }
    public required string DisplayName { get; init; }
    public string? PeerName { get; init; }
    public Guid? AvatarPictureId { get; init; }
}

public sealed record SocialUserDirectoryEntryDto
{
    public required SocialUserIdentityDto Identity { get; init; }
}

public sealed record SocialUserMediaCardDto
{
    public required FederatedMediaRef Media { get; init; }
    public FederatedSocialItemStatus Status { get; init; }
    public Guid? LocalMediaId { get; init; }
    public Guid? RemoteIndexedFileId { get; init; }
    public Guid? CoverPictureId { get; init; }
}

public sealed record SocialUserReviewViewDto
{
    public required Guid Id { get; init; }
    public required string Text { get; init; }
    public string? Emoji { get; init; }
    public int Rating { get; init; }
    public required DateTimeOffset Created { get; init; }
    public required SocialUserMediaCardDto Media { get; init; }
}

public sealed record SocialUserPlaybackViewDto
{
    public Guid? LocalMediaId { get; init; }
    public string? MediaTitle { get; init; }
    public MediaType? MediaType { get; init; }
    public string? MediaHref { get; init; }
    public string? ImageUrl { get; init; }
    /// <summary>Artist, serie and episode code, or year.</summary>
    public string? MediaDetail { get; init; }
    /// <summary>Backdrop of a movie, when it has one.</summary>
    public string? WideImageUrl { get; init; }
    public required DateTimeOffset EndedAt { get; init; }
}

public sealed record SocialUserCollectionCardDto
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public MediaType? MediaType { get; init; }
    public Guid? CoverPictureId { get; init; }
    public int ItemCount { get; init; }
    public IReadOnlyList<SocialUserMediaCardDto> PreviewItems { get; init; } = [];
}

public sealed record SocialUserPlaylistCardDto
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public MediaType? MediaType { get; init; }
    public bool IsDynamic { get; init; }
    public Guid? CoverPictureId { get; init; }
    public int ItemCount { get; init; }
    public IReadOnlyList<SocialUserMediaCardDto> PreviewItems { get; init; } = [];
}

public sealed record SocialUserProfileVisibleSectionsDto
{
    public bool Reviews { get; init; }
    public bool PlaybackHistory { get; init; }
    public bool TasteProfile { get; init; }
    public bool Retrospective { get; init; }
    public bool Collections { get; init; }
    public bool Playlists { get; init; }
    public bool DynamicPlaylists { get; init; }
}

public sealed record SocialUserProfileDto
{
    public required SocialUserIdentityDto Identity { get; init; }
    public SocialUserProfileVisibleSectionsDto VisibleSections { get; init; } = new();
    public IReadOnlyList<SocialUserReviewViewDto> RecentReviews { get; init; } = [];
    public IReadOnlyList<SocialUserPlaybackViewDto> RecentPlayback { get; init; } = [];

    /// <summary>Null when the viewer may not see it, or when there is nothing to build it from.</summary>
    public TasteProfileDto? TasteProfile { get; init; }

    /// <summary>The latest retrospective the owner shares with the viewer. Null when there is none.</summary>
    public RetrospectiveDto? Retrospective { get; init; }
    public IReadOnlyList<SocialUserCollectionCardDto> Collections { get; init; } = [];
    public IReadOnlyList<SocialUserPlaylistCardDto> Playlists { get; init; } = [];
    public IReadOnlyList<SocialUserPlaylistCardDto> DynamicPlaylists { get; init; } = [];
}

public sealed record SharedCollectionBrowseDto
{
    public required SocialUserIdentityDto Owner { get; init; }
    public required Guid CollectionId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public MediaType? MediaType { get; init; }
    public int ItemCount { get; init; }
    public bool IsPublic { get; init; }
    public MetadataPictureDto? CoverPicture { get; init; }
    public IReadOnlyList<MetadataPictureDto> PreviewPictures { get; init; } = [];
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset LastModified { get; init; }
}

public sealed record SharedPlaylistBrowseDto
{
    public required SocialUserIdentityDto Owner { get; init; }
    public required Guid PlaylistId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public MediaType? MediaType { get; init; }
    public bool IsDynamic { get; init; }
    public int ItemCount { get; init; }
    public MetadataPictureDto? CoverPicture { get; init; }
    public IReadOnlyList<MetadataPictureDto> PreviewPictures { get; init; } = [];
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset LastModified { get; init; }
}
