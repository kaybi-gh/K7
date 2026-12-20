using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MetadataPictures.Services;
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
public record DeleteMediaRequestCommand(Guid Id) : IRequest, IChangesAdminRequestQueue;

public class DeleteMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MetadataPictureDeletionService pictureDeletion)
    : IRequestHandler<DeleteMediaRequestCommand>
{
    public async Task Handle(DeleteMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests
            .Include(r => r.Participants)
            .Include(r => r.PosterPicture).ThenInclude(p => p!.Variants)
            .FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (currentUser.IsInRole(Roles.Administrator))
        {
            Remove(request);
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        // A request of someone else reads as missing, so its existence is not revealed.
        if (!request.HasRequester(userId))
            throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (request.Status != MediaRequestStatus.Pending)
            throw new ForbiddenAccessException();

        // The author leaves: the earliest account still waiting leads the request, with the
        // follows it started. The last account takes the request along.
        if (!await MediaRequestLead.HandOverAsync(context, request, userId, cancellationToken))
            Remove(request);

        await context.SaveChangesAsync(cancellationToken);
    }

    // The copy of its poster goes with it, files included.
    private void Remove(MediaRequest request)
    {
        if (request.PosterPicture is { } poster)
            pictureDeletion.Remove(poster);

        context.MediaRequests.Remove(request);
    }
}
