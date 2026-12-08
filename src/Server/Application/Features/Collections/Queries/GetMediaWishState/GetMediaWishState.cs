using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Queries.GetMediaWishState;

/// <summary>Whether a media of the catalog is in the default wish collection of the account.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMediaWishStateQuery(Guid MediaId) : IRequest<bool>;

public class GetMediaWishStateQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetMediaWishStateQuery, bool>
{
    public async Task<bool> Handle(GetMediaWishStateQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return false;

        return await context.CollectionItems
            .AsNoTracking()
            .AnyAsync(
                i => i.MediaId == request.MediaId
                    && i.Collection.UserId == userId
                    && i.Collection.IsDefault
                    && i.Collection.Kind == CollectionKind.Wishes,
                cancellationToken);
    }
}
