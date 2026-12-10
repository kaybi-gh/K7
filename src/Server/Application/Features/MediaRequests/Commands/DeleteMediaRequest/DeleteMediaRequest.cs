using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;

/// <summary>
/// Takes a request back. An account waiting for it withdraws its voice while nobody decided:
/// the request no longer counts in its quota, as a removed request did. The request stays for
/// the other accounts waiting for it; when the author withdraws, the earliest of them leads it.
/// The last account to withdraw removes it. An administrator removes any request whole.
/// Nothing is cancelled at the service that fetches the title.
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

        var request = await context.MediaRequests
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (currentUser.IsInRole(Roles.Administrator))
        {
            context.MediaRequests.Remove(request);
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        // A request of someone else reads as missing, so its existence is not revealed.
        if (!request.HasRequester(userId))
            throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (request.Status != MediaRequestStatus.Pending)
            throw new ForbiddenAccessException();

        var others = request.Participants
            .Where(p => p.UserId != userId)
            .OrderBy(p => p.JoinedAt)
            .ToList();
        var authorStays = request.UserId != userId;
        if (!authorStays && others.Count == 0)
        {
            context.MediaRequests.Remove(request);
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        foreach (var own in request.Participants.Where(p => p.UserId == userId).ToList())
            context.MediaRequestParticipants.Remove(own);

        // The author leaves: the earliest account still waiting leads the request.
        if (!authorStays)
            request.UserId = others[0].UserId;

        await context.SaveChangesAsync(cancellationToken);
    }
}
