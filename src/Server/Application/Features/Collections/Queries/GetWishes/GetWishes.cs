using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Entities.Collections;

namespace K7.Server.Application.Features.Collections.Queries.GetWishes;

/// <summary>
/// The default wish collection of the account: where the former watchlist address leads and
/// what the one-click "my wishes" actions use. It is made the first time it is asked for.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetWishesQuery : IRequest<WishesDto>;

public class GetWishesQueryHandler(IUser currentUser, WishCollectionService wishes)
    : IRequestHandler<GetWishesQuery, WishesDto>
{
    public async Task<WishesDto> Handle(GetWishesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var collection = await wishes.GetOrCreateDefaultAsync(userId, cancellationToken);
        return new WishesDto
        {
            CollectionId = collection.Id,
            Title = collection.Title,
            IsHidden = collection.IsHidden
        };
    }
}
