using K7.Server.Application.Common.Mappings;
using K7.Server.Domain.Entities.Collections;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Server.Application.Common.Mappings;

public static class CollectionMappings
{
    extension(Collection domain)
    {
        public CollectionDto ToCollectionDto() => new()
        {
            Id = domain.Id,
            Title = domain.Title,
            Description = domain.Description,
            IsPublic = domain.IsPublic,
            VisibilityScope = domain.VisibilityScope,
            UserId = domain.UserId,
            MediaType = domain.MediaType,
            LibraryGroupId = domain.LibraryGroupId,
            IsDynamic = domain.RuleFilter is not null,
            Kind = domain.Kind,
            IsDefault = domain.IsDefault,
            IsHidden = domain.IsHidden,
            RuleFilter = domain.RuleFilter?.ToRuleGroupDto(),
            Limit = domain.Limit,
            OrderBy = domain.OrderBy,
            OrderDescending = domain.OrderDescending,
            LastEvaluatedAt = domain.LastEvaluatedAt,
            CoverPicture = domain.CoverPicture?.ToMetadataPictureDto(),
            PreviewImageUrls = domain.ToPreviewImageUrls(),
            ItemCount = domain.Items.Count,
            Created = domain.Created,
            LastModified = domain.LastModified
        };

        public LiteCollectionDto ToLiteCollectionDto() => new()
        {
            Id = domain.Id,
            Title = domain.Title,
            Description = domain.Description,
            IsPublic = domain.IsPublic,
            VisibilityScope = domain.VisibilityScope,
            UserId = domain.UserId,
            MediaType = domain.MediaType,
            IsDynamic = domain.RuleFilter is not null,
            Kind = domain.Kind,
            IsDefault = domain.IsDefault,
            IsHidden = domain.IsHidden,
            CoverPicture = domain.CoverPicture?.ToMetadataPictureDto(),
            PreviewPictures = domain.ToPreviewPictureDtos(),
            PreviewImageUrls = domain.ToPreviewImageUrls(),
            ItemCount = domain.Items.Count,
            Created = domain.Created,
            LastModified = domain.LastModified
        };
    }

    extension(CollectionItem domain)
    {
        /// <summary>
        /// The entry as a media of the catalog, or as the title of the provider when
        /// <paramref name="external"/> is given: a title the server does not have, or a media the
        /// viewer may not open.
        /// </summary>
        public CollectionItemDto ToCollectionItemDto(ExternalTitleDto? external = null) => new()
        {
            Id = domain.Id,
            CollectionId = domain.CollectionId,
            Order = domain.Order,
            Media = external is null ? domain.Media?.ToLiteMediaDto() : null,
            External = external
        };
    }
}
