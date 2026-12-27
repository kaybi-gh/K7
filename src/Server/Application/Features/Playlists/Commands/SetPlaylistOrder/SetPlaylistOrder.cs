using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Playlists.Commands.SetPlaylistOrder;

/// <summary>
/// Orders the items of a playlist all at once. The items the caller did not name (it may not see
/// all of them) keep their place: the named ones share out the places they already had.
/// </summary>
public record SetPlaylistOrderCommand : IRequest
{
    public required Guid PlaylistId { get; init; }
    public required IReadOnlyList<Guid> ItemIds { get; init; }
}

public class SetPlaylistOrderCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<SetPlaylistOrderCommand>
{
    public async Task Handle(SetPlaylistOrderCommand request, CancellationToken cancellationToken)
    {
        var playlist = await context.Playlists
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == request.PlaylistId && p.UserId == currentUser.Id!.Value, cancellationToken);

        Guard.Against.NotFound(request.PlaylistId, playlist);

        var byId = playlist.Items.ToDictionary(i => i.Id);

        // An item removed since the caller read the list is no reason to refuse the rest.
        var named = request.ItemIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        var places = named.Select(i => i.Order).Order().ToList();

        for (var index = 0; index < named.Count; index++)
            named[index].Order = places[index];

        playlist.AddDomainEvent(new PlaylistUpdatedEvent(playlist));
        await context.SaveChangesAsync(cancellationToken);
    }
}
