using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.DeleteMediaIssue;

/// <summary>Removes a problem report, open or closed. The playback report it links to stays.</summary>
[Authorize(Roles = Roles.Administrator)]
public record DeleteMediaIssueCommand(Guid Id) : IRequest;

public class DeleteMediaIssueCommandHandler(IApplicationDbContext context)
    : IRequestHandler<DeleteMediaIssueCommand>
{
    public async Task Handle(DeleteMediaIssueCommand command, CancellationToken cancellationToken)
    {
        var issue = await context.MediaIssues.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaIssue));

        context.MediaIssues.Remove(issue);
        await context.SaveChangesAsync(cancellationToken);
    }
}
