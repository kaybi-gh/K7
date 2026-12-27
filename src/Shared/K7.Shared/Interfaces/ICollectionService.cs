using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Requests;

namespace K7.Shared.Interfaces;

public interface ICollectionService
{
    Task<PaginatedListDto<LiteCollectionDto>?> GetCollectionsAsync(int pageNumber = 1, int pageSize = 20, MediaType? mediaType = null, bool? isPublic = null, LibraryItemOrderingOption? orderBy = null, CollectionKind? kind = null, bool includeHidden = false, CancellationToken cancellationToken = default);
    Task<CollectionDto?> GetCollectionAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PaginatedListDto<CollectionItemDto>?> GetCollectionItemsAsync(Guid collectionId, int pageNumber = 1, int pageSize = 50, bool includeUnavailable = false, CancellationToken cancellationToken = default);
    Task<Guid> CreateCollectionAsync(CreateCollectionRequest request, CancellationToken cancellationToken = default);
    Task UpdateCollectionAsync(Guid id, UpdateCollectionRequest request, CancellationToken cancellationToken = default);
    Task DeleteCollectionAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid> UploadCollectionCoverAsync(Guid collectionId, Stream stream, string fileName, CancellationToken cancellationToken = default);
    Task<Guid> SetCollectionCoverFromPictureAsync(Guid collectionId, Guid sourcePictureId, CancellationToken cancellationToken = default);
    Task RemoveCollectionCoverAsync(Guid collectionId, CancellationToken cancellationToken = default);
    Task<Guid> AddCollectionItemAsync(Guid collectionId, Guid mediaId, CancellationToken cancellationToken = default);
    Task RemoveCollectionItemAsync(Guid collectionId, Guid itemId, CancellationToken cancellationToken = default);
    Task EvaluateCollectionAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Adds a title of the provider, in the catalog or not, to a wish collection.</summary>
    Task<Guid> AddCollectionTitleAsync(Guid collectionId, MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>Makes a wish collection the one the "my wishes" actions use.</summary>
    Task SetDefaultWishCollectionAsync(Guid collectionId, CancellationToken cancellationToken = default);

    /// <summary>Hides a collection from the lists of its owner, or shows it again.</summary>
    Task SetCollectionHiddenAsync(Guid collectionId, bool hidden, CancellationToken cancellationToken = default);

    /// <summary>The default wish collection of the account, made the first time it is asked for.</summary>
    Task<WishesDto?> GetWishesAsync(CancellationToken cancellationToken = default);

    /// <summary>Keeps a title of the provider in the default wish collection.</summary>
    Task AddWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>Takes a title of the provider out of the default wish collection.</summary>
    Task RemoveWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>Whether a media of the catalog is in the default wish collection.</summary>
    Task<bool> IsMediaWishedAsync(Guid mediaId, CancellationToken cancellationToken = default);
    /// <summary>The wish lists that take a media of the catalog, the default one first, and which of them hold it.</summary>
    Task<IReadOnlyList<MediaWishListDto>?> GetMediaWishListsAsync(Guid mediaId, CancellationToken cancellationToken = default);

    /// <summary>Keeps a media of the catalog in the default wish collection.</summary>
    Task AddMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default);

    /// <summary>Takes a media of the catalog out of the default wish collection.</summary>
    Task RemoveMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default);
}
