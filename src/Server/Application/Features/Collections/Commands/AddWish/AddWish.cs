using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.AddWish;

/// <summary>
/// Keeps a title of the provider in the default wish collection of the account, made when it
/// has none. Adding it twice changes nothing.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record AddWishCommand(MediaType MediaType, string ExternalId) : IRequest<Guid>;

public class AddWishCommandHandler(IUser currentUser, WishCollectionService wishes)
    : IRequestHandler<AddWishCommand, Guid>
{
    public async Task<Guid> Handle(AddWishCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var collection = await wishes.GetOrCreateDefaultAsync(userId, cancellationToken);
        return await wishes.AddTitleAsync(collection, request.MediaType, request.ExternalId, cancellationToken);
    }
}
