using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Collections.Commands.DeleteCollection;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record DeleteCollectionCommand(Guid Id) : IRequest;

public class DeleteCollectionCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<DeleteCollectionCommand>
{
    public async Task Handle(DeleteCollectionCommand request, CancellationToken cancellationToken)
    {
        var entity = await context.Collections
            .FirstOrDefaultAsync(c => c.Id == request.Id && c.UserId == currentUser.Id!.Value, cancellationToken);

        Guard.Against.NotFound(request.Id, entity);

        // The one-click "my wishes" actions need it: another wish collection must become the
        // default first. It can be hidden instead.
        if (entity.IsDefault)
            throw CollectionRules.Invalid(nameof(request.Id), "The default wish collection cannot be deleted.");

        context.Collections.Remove(entity);
        entity.AddDomainEvent(new CollectionDeletedEvent(entity));
        await context.SaveChangesAsync(cancellationToken);
    }
}
