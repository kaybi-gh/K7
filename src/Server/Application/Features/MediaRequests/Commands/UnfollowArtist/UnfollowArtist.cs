using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Commands.UnfollowArtist;

/// <summary>
/// Stops asking for what an artist releases. The request and the albums it already brought
/// stay as they are. Its author may do it, and so may an administrator.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record UnfollowArtistCommand(Guid RequestId) : IRequest;

public class UnfollowArtistCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<UnfollowArtistCommand>
{
    public async Task Handle(UnfollowArtistCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests
            .FirstOrDefaultAsync(r => r.Id == command.RequestId && r.MediaType == MediaType.MusicArtist, cancellationToken)
            ?? throw new NotFoundException(command.RequestId.ToString(), nameof(MediaRequest));

        // A request of someone else reads as missing, so its existence is not revealed.
        if (request.UserId != userId && !currentUser.IsInRole(Roles.Administrator))
            throw new NotFoundException(command.RequestId.ToString(), nameof(MediaRequest));

        if (!request.FollowNewReleases)
            return;

        request.FollowNewReleases = false;
        await context.SaveChangesAsync(cancellationToken);
    }
}
