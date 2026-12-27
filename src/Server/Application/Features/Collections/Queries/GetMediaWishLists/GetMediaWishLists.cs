using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Collections;

namespace K7.Server.Application.Features.Collections.Queries.GetMediaWishLists;

/// <summary>
/// The wish lists of the account that take a media of the catalog, and which of them hold it. The
/// default list comes first, even when the account has none yet. Hidden lists are left out.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMediaWishListsQuery(Guid MediaId) : IRequest<IReadOnlyList<MediaWishListDto>>;

public class GetMediaWishListsQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetMediaWishListsQuery, IReadOnlyList<MediaWishListDto>>
{
    public async Task<IReadOnlyList<MediaWishListDto>> Handle(GetMediaWishListsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return [];

        var mediaType = await context.Medias
            .AsNoTracking()
            .Where(m => m.Id == request.MediaId)
            .Select(m => (MediaType?)m.Type)
            .FirstOrDefaultAsync(cancellationToken);
        if (mediaType is null)
            return [];

        var lists = await context.Collections
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.Kind == CollectionKind.Wishes && c.RuleFilter == null)
            .Where(c => c.MediaType == null || c.MediaType == mediaType)
            .Where(c => c.IsDefault || !c.IsHidden)
            .OrderByDescending(c => c.IsDefault)
            .ThenBy(c => c.Title)
            .Select(c => new MediaWishListDto
            {
                Id = c.Id,
                Title = c.Title,
                IsDefault = c.IsDefault,
                ItemId = c.Items.Where(i => i.MediaId == request.MediaId).Select(i => (Guid?)i.Id).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var hasDefault = lists.Exists(l => l.IsDefault)
            || await context.Collections.AnyAsync(
                c => c.UserId == userId && c.IsDefault && c.Kind == CollectionKind.Wishes, cancellationToken);
        if (!hasDefault)
            lists.Insert(0, new MediaWishListDto { Title = Collection.DefaultWishesTitle, IsDefault = true });

        return lists;
    }
}
