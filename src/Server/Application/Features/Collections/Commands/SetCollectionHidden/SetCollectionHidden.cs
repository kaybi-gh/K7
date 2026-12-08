using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Collections.Commands.SetCollectionHidden;

/// <summary>
/// Hides a collection of the account from its lists of collections, or shows it again. It is
/// how the default wish collection, which cannot be deleted, is put away.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SetCollectionHiddenCommand(Guid Id, bool Hidden) : IRequest;

public class SetCollectionHiddenCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<SetCollectionHiddenCommand>
{
    public async Task Handle(SetCollectionHiddenCommand request, CancellationToken cancellationToken)
    {
        var collection = await context.Collections
            .FirstOrDefaultAsync(c => c.Id == request.Id && c.UserId == currentUser.Id!.Value, cancellationToken);

        Guard.Against.NotFound(request.Id, collection);

        if (collection.IsHidden == request.Hidden)
            return;

        collection.IsHidden = request.Hidden;
        await context.SaveChangesAsync(cancellationToken);
    }
}
