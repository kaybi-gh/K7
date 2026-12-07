using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Watchlist.Commands.AddWatchlistItem;

/// <summary>Keeps a title of the provider in the watchlist of the user. Adding it twice changes nothing.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record AddWatchlistItemCommand(MediaType MediaType, string ExternalId) : IRequest<Guid>;

public class AddWatchlistItemCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    TimeProvider timeProvider)
    : IRequestHandler<AddWatchlistItemCommand, Guid>
{
    public async Task<Guid> Handle(AddWatchlistItemCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Watchlist || !access.CanBrowse)
            throw new ForbiddenAccessException();

        var details = await catalog.GetDetailsAsync(command.MediaType, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var providerName = catalog.GetProviderName(command.MediaType);
        var existing = await context.WatchlistItems
            .FirstOrDefaultAsync(
                i => i.UserId == userId
                    && i.ProviderName == providerName
                    && i.ExternalId == command.ExternalId
                    && i.MediaType == command.MediaType,
                cancellationToken);

        if (existing is not null)
            return existing.Id;

        var item = new WatchlistItem
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MediaType = command.MediaType,
            ProviderName = providerName,
            ExternalId = command.ExternalId,
            Title = details.Title.Title,
            ReleaseYear = details.Title.ReleaseYear,
            PosterUrl = details.Title.PosterUrl,
            Subtitle = details.Title.Subtitle,
            AddedAt = timeProvider.GetUtcNow()
        };

        context.WatchlistItems.Add(item);
        await context.SaveChangesAsync(cancellationToken);
        return item.Id;
    }
}
