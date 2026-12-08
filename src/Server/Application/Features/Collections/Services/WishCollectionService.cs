using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Collections.Commands.CreateCollection;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Services;

/// <summary>
/// The wish collections of an account: the default one, made the first time it is needed, and
/// the entries of a title the server does not have.
/// </summary>
public sealed class WishCollectionService(
    IApplicationDbContext context,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The types of titles outside the catalog a wish collection may hold.
    /// </summary>
    public static bool IsWishable(MediaType mediaType) =>
        mediaType is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist;

    /// <summary>The default wish collection of the account, made when it has none.</summary>
    public Task<Collection> GetOrCreateDefaultAsync(Guid userId, CancellationToken cancellationToken = default) =>
        DefaultWishCollection.GetOrCreateAsync(context, userId, cancellationToken);

    /// <summary>
    /// Adds a title of the provider to a wish collection, with what the provider says of it.
    /// Adding it twice changes nothing. A title the catalog already has points to its media at
    /// once, and is not announced as an arrival.
    /// </summary>
    public async Task<Guid> AddTitleAsync(
        Collection collection, MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        if (collection.Kind != CollectionKind.Wishes)
            throw CollectionRules.Invalid("CollectionId", "Only a wish collection can hold a title the server does not have.");

        if (!IsWishable(mediaType))
            throw CollectionRules.Invalid("MediaType", $"A title of type {mediaType} cannot be wished.");

        if (collection.MediaType is { } onlyType && onlyType != mediaType)
            throw CollectionRules.Invalid("MediaType", $"Cannot add a title of type {mediaType} to a collection of type {onlyType}.");

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanBrowse)
            throw new ForbiddenAccessException();

        var providerName = catalog.GetProviderName(mediaType);
        var existing = await context.CollectionItems
            .FirstOrDefaultAsync(
                i => i.CollectionId == collection.Id
                    && i.ProviderName == providerName
                    && i.ExternalId == externalId
                    && i.ExternalMediaType == mediaType,
                cancellationToken);
        if (existing is not null)
            return existing.Id;

        var details = await catalog.GetDetailsAsync(mediaType, externalId, cancellationToken)
            ?? throw new NotFoundException(externalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var now = timeProvider.GetUtcNow();
        var match = (await ExternalCatalogMatcher.FindAsync(context, providerName, [externalId], cancellationToken))
            .FirstOrDefault(m => m.MediaType == mediaType);
        Guid? mediaId = match == default ? null : match.MediaId;

        // The catalog already has it: the entry is that media. One already in the collection stays the only one.
        if (mediaId is { } catalogId)
        {
            var asMedia = await context.CollectionItems
                .FirstOrDefaultAsync(i => i.CollectionId == collection.Id && i.MediaId == catalogId, cancellationToken);
            if (asMedia is not null)
                return asMedia.Id;
        }

        var item = new CollectionItem
        {
            Id = Guid.NewGuid(),
            CollectionId = collection.Id,
            MediaId = mediaId,
            Order = await NextOrderAsync(collection.Id, cancellationToken),
            AddedAt = now,
            ProviderName = providerName,
            ExternalId = externalId,
            ExternalMediaType = mediaType,
            ExternalTitle = details.Title.Title,
            ExternalYear = details.Title.ReleaseYear,
            ExternalPosterUrl = details.Title.PosterUrl,
            ExternalSubtitle = details.Title.Subtitle,
            AnnouncedAt = mediaId is null ? null : now
        };

        context.CollectionItems.Add(item);
        await context.SaveChangesAsync(cancellationToken);
        return item.Id;
    }

    /// <summary>
    /// Adds a media of the catalog to a collection of either kind. Adding it twice changes nothing.
    /// </summary>
    public async Task<Guid> AddMediaAsync(Collection collection, Guid mediaId, CancellationToken cancellationToken = default)
    {
        if (collection.RuleFilter is not null)
            throw CollectionRules.Invalid("CollectionId", "Cannot add items to a dynamic collection.");

        var media = await context.Medias
            .Where(m => m.Id == mediaId)
            .Select(m => new { m.Id, m.Type })
            .FirstOrDefaultAsync(cancellationToken);

        Guard.Against.NotFound(mediaId, media);

        if (collection.MediaType.HasValue && media.Type != collection.MediaType.Value)
            throw CollectionRules.Invalid("MediaId", $"Cannot add a media of type {media.Type} to a collection of type {collection.MediaType.Value}.");

        if (!AllowedCollectionMediaTypes.Values.Contains(media.Type))
            throw CollectionRules.Invalid("MediaId", $"Only media of types {string.Join(", ", AllowedCollectionMediaTypes.Values)} can be added to collections.");

        var existing = await context.CollectionItems
            .FirstOrDefaultAsync(i => i.CollectionId == collection.Id && i.MediaId == mediaId, cancellationToken);
        if (existing is not null)
            return existing.Id;

        var item = new CollectionItem
        {
            Id = Guid.NewGuid(),
            CollectionId = collection.Id,
            MediaId = mediaId,
            Order = await NextOrderAsync(collection.Id, cancellationToken),
            AddedAt = timeProvider.GetUtcNow()
        };

        context.CollectionItems.Add(item);
        await context.SaveChangesAsync(cancellationToken);
        return item.Id;
    }

    private async Task<int> NextOrderAsync(Guid collectionId, CancellationToken cancellationToken) =>
        (await context.CollectionItems
            .Where(i => i.CollectionId == collectionId)
            .Select(i => (int?)i.Order)
            .MaxAsync(cancellationToken) ?? -1) + 1;
}
