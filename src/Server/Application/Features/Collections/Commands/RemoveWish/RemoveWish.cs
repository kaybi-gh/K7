using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.RemoveWish;

/// <summary>
/// Takes a title of the provider out of the default wish collection of the account, whether it
/// reached the catalog or not. Taking out a title that is not there changes nothing.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record RemoveWishCommand(MediaType MediaType, string ExternalId) : IRequest;

public class RemoveWishCommandHandler(IApplicationDbContext context, IUser currentUser, ExternalCatalogService catalog)
    : IRequestHandler<RemoveWishCommand>
{
    public async Task Handle(RemoveWishCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        // The title may also be in the wishes as its media of the catalog, wished from its page.
        var providerName = catalog.GetProviderName(request.MediaType);
        var mediaIds = (await ExternalCatalogMatcher.FindAsync(context, providerName, [request.ExternalId], cancellationToken))
            .Where(m => m.MediaType == request.MediaType)
            .Select(m => (Guid?)m.MediaId)
            .ToList();

        var items = await context.CollectionItems
            .Where(i => i.Collection.UserId == userId
                && i.Collection.IsDefault
                && i.Collection.Kind == CollectionKind.Wishes
                && ((i.ProviderName == providerName && i.ExternalId == request.ExternalId && i.ExternalMediaType == request.MediaType)
                    || mediaIds.Contains(i.MediaId)))
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
            return;

        context.CollectionItems.RemoveRange(items);
        await context.SaveChangesAsync(cancellationToken);
    }
}
