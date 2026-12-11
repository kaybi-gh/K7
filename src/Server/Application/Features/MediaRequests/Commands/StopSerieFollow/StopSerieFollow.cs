using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.StopSerieFollow;

/// <summary>
/// Stops a follow of a series, waiting or accepted. The requests it already made stay as they
/// are. Its author may do it, and so may an administrator; for anyone else it does not exist.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record StopSerieFollowCommand(Guid FollowId) : IRequest, IChangesAdminRequestQueue;

public class StopSerieFollowCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<StopSerieFollowCommand>
{
    public async Task Handle(StopSerieFollowCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var follow = await context.SerieFollows.FirstOrDefaultAsync(f => f.Id == command.FollowId, cancellationToken)
            ?? throw new NotFoundException(command.FollowId.ToString(), nameof(SerieFollow));

        if (follow.UserId != userId && !currentUser.IsInRole(Roles.Administrator))
            throw new NotFoundException(command.FollowId.ToString(), nameof(SerieFollow));

        context.SerieFollows.Remove(follow);
        await context.SaveChangesAsync(cancellationToken);
    }
}
