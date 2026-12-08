using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.AddCollectionTitle;

/// <summary>
/// Adds a title of the metadata provider to one wish collection of the account, whether the
/// server has it or not. Adding it twice changes nothing.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record AddCollectionTitleCommand(Guid CollectionId, MediaType MediaType, string ExternalId) : IRequest<Guid>;

public class AddCollectionTitleCommandHandler(IApplicationDbContext context, IUser currentUser, WishCollectionService wishes)
    : IRequestHandler<AddCollectionTitleCommand, Guid>
{
    public async Task<Guid> Handle(AddCollectionTitleCommand request, CancellationToken cancellationToken)
    {
        var collection = await context.Collections
            .FirstOrDefaultAsync(c => c.Id == request.CollectionId && c.UserId == currentUser.Id!.Value, cancellationToken);

        Guard.Against.NotFound(request.CollectionId, collection);

        return await wishes.AddTitleAsync(collection, request.MediaType, request.ExternalId, cancellationToken);
    }
}
