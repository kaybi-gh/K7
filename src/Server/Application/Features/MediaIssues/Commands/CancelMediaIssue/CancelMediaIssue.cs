using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.CancelMediaIssue;

/// <summary>
/// Takes back a problem the account reported, while nobody closed it. A problem of another
/// account reads as missing, so its existence is not revealed.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record CancelMediaIssueCommand(Guid Id) : IRequest;

public class CancelMediaIssueCommandHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<CancelMediaIssueCommand>
{
    public async Task Handle(CancelMediaIssueCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var issue = await context.MediaIssues.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (issue is null || issue.UserId != userId)
            throw new NotFoundException(command.Id.ToString(), nameof(MediaIssue));

        if (!issue.IsOpen)
            throw new ForbiddenAccessException();

        context.MediaIssues.Remove(issue);
        await context.SaveChangesAsync(cancellationToken);
    }
}
