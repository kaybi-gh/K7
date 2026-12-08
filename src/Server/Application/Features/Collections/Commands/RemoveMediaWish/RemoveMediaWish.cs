using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.RemoveMediaWish;

/// <summary>
/// Takes a media of the catalog out of the default wish collection of the account, also when it
/// was wished before the server had it. Taking out a media that is not there changes nothing.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record RemoveMediaWishCommand(Guid MediaId) : IRequest;

public class RemoveMediaWishCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<RemoveMediaWishCommand>
{
    public async Task Handle(RemoveMediaWishCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var items = await context.CollectionItems
            .Where(i => i.Collection.UserId == userId
                && i.Collection.IsDefault
                && i.Collection.Kind == CollectionKind.Wishes
                && i.MediaId == request.MediaId)
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
            return;

        context.CollectionItems.RemoveRange(items);
        await context.SaveChangesAsync(cancellationToken);
    }
}
