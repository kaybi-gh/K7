using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.SetDefaultWishCollection;

/// <summary>
/// Makes one wish collection of the account the one the "my wishes" actions use. The former
/// default stays as it is, and can then be deleted. The new default is shown again if it was hidden.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SetDefaultWishCollectionCommand(Guid Id) : IRequest, ITransactionRequest;

public class SetDefaultWishCollectionCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<SetDefaultWishCollectionCommand>
{
    public async Task Handle(SetDefaultWishCollectionCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id!.Value;
        var collection = await context.Collections
            .FirstOrDefaultAsync(c => c.Id == request.Id && c.UserId == userId, cancellationToken);

        Guard.Against.NotFound(request.Id, collection);

        if (collection.Kind != CollectionKind.Wishes)
            throw CollectionRules.Invalid(nameof(request.Id), "Only a wish collection can be the default one.");

        if (collection.IsDefault)
            return;

        var former = await context.Collections
            .Where(c => c.UserId == userId && c.IsDefault)
            .ToListAsync(cancellationToken);

        // The unique index allows one default at a time: the former one lets go first. Both writes
        // are in the transaction of the request.
        foreach (var other in former)
            other.IsDefault = false;
        await context.SaveChangesAsync(cancellationToken);

        collection.IsDefault = true;
        collection.IsHidden = false;
        await context.SaveChangesAsync(cancellationToken);
    }
}
