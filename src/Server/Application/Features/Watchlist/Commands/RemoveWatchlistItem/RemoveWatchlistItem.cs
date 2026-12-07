using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Watchlist.Commands.RemoveWatchlistItem;

/// <summary>
/// Takes a title out of the watchlist of the user. It works when the watchlist is switched
/// off too, so nothing stays kept against the will of the user.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record RemoveWatchlistItemCommand(MediaType MediaType, string ExternalId) : IRequest;

public class RemoveWatchlistItemCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<RemoveWatchlistItemCommand>
{
    public async Task Handle(RemoveWatchlistItemCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var items = await context.WatchlistItems
            .Where(i => i.UserId == userId && i.ExternalId == command.ExternalId && i.MediaType == command.MediaType)
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
            return;

        context.WatchlistItems.RemoveRange(items);
        await context.SaveChangesAsync(cancellationToken);
    }
}
