using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Medias;

namespace K7.Server.Application.Features.Collections.Queries.GetCollection;

public record GetCollectionQuery(Guid Id) : IRequest<Collection>;

public class GetCollectionQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetCollectionQuery, Collection>
{
    // A few more than a cover shows, as an entry may have no picture.
    private const int PreviewItemCount = 12;

    public async Task<Collection> Handle(GetCollectionQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;

        var entity = await context.Collections
            .Include(c => c.CoverPicture)
                .ThenInclude(cp => cp!.Variants)
            .Include(c => c.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.Id && (c.IsPublic || c.UserId == userId), cancellationToken);

        Guard.Against.NotFound(request.Id, entity);

        await AttachPreviewMediasAsync(entity, cancellationToken);

        return entity;
    }

    /// <summary>Only the first entries get their media: they make the cover, and a collection can be long.</summary>
    private async Task AttachPreviewMediasAsync(Collection collection, CancellationToken cancellationToken)
    {
        var medias = await context.CollectionItems
            .Include(i => i.Media)
                .ThenInclude(m => m!.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(i => (i.Media as MusicTrack)!.Album)
                .ThenInclude(a => a!.Pictures)
                    .ThenInclude(p => p.Variants)
            .Where(i => i.CollectionId == collection.Id && i.MediaId != null)
            .OrderBy(i => i.Order)
            .ThenBy(i => i.Id)
            .Take(PreviewItemCount)
            .AsSplitQuery()
            .AsNoTracking()
            .ToDictionaryAsync(i => i.Id, i => i.Media, cancellationToken);

        foreach (var item in collection.Items)
        {
            if (medias.TryGetValue(item.Id, out var media))
                item.Media = media;
        }
    }
}
