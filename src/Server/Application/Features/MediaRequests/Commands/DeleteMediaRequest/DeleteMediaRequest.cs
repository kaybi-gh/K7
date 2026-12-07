using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;

/// <summary>
/// Removes a request. Its author may take it back while nobody decided; an administrator may
/// remove any. Nothing is cancelled at the service that fetches the title.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record DeleteMediaRequestCommand(Guid Id) : IRequest;

public class DeleteMediaRequestCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<DeleteMediaRequestCommand>
{
    public async Task Handle(DeleteMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (!currentUser.IsInRole(Roles.Administrator))
        {
            // A request of someone else reads as missing, so its existence is not revealed.
            if (request.UserId != userId)
                throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

            if (request.Status != MediaRequestStatus.Pending)
                throw new ForbiddenAccessException();
        }

        context.MediaRequests.Remove(request);
        await context.SaveChangesAsync(cancellationToken);
    }
}
