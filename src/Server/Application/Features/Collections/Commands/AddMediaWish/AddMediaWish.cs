using K7.Server.Application.Common.Behaviours;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Collections.Commands.AddMediaWish;

/// <summary>
/// Keeps a media of the catalog in the default wish collection of the account, made when it
/// has none. Adding it twice changes nothing.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record AddMediaWishCommand(Guid MediaId) : IRequest<Guid>, IMediaScopedRequest;

public class AddMediaWishCommandHandler(IUser currentUser, WishCollectionService wishes)
    : IRequestHandler<AddMediaWishCommand, Guid>
{
    public async Task<Guid> Handle(AddMediaWishCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var collection = await wishes.GetOrCreateDefaultAsync(userId, cancellationToken);
        return await wishes.AddMediaAsync(collection, request.MediaId, cancellationToken);
    }
}
