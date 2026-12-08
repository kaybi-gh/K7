using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.ReopenMediaIssue;

/// <summary>
/// Opens a closed problem again: the fix did not hold, or it was dismissed by mistake. The note
/// and who closed it are cleared. Refused when the reporter sent the same problem again since
/// (<see cref="MediaIssueErrorCodes.AlreadyReported"/>): one is open at a time.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record ReopenMediaIssueCommand(Guid Id) : IRequest<MediaIssueDto>;

public class ReopenMediaIssueCommandHandler(
    IApplicationDbContext context,
    MediaIssueReader reader,
    MediaIssueEventPublisher events)
    : IRequestHandler<ReopenMediaIssueCommand, MediaIssueDto>
{
    public async Task<MediaIssueDto> Handle(ReopenMediaIssueCommand command, CancellationToken cancellationToken)
    {
        var issue = await context.MediaIssues.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaIssue));

        if (issue.IsOpen)
            throw new UnprocessableEntityException(MediaIssueErrorCodes.AlreadyOpen);

        var reported = await context.MediaIssues
            .AsNoTracking()
            .AnyAsync(
                i => i.Id != issue.Id
                    && i.UserId == issue.UserId
                    && i.MediaId == issue.MediaId
                    && i.Problem == issue.Problem
                    && i.Status == MediaIssueStatus.Open,
                cancellationToken);
        if (reported)
            throw new UnprocessableEntityException(MediaIssueErrorCodes.AlreadyReported);

        issue.Status = MediaIssueStatus.Open;
        issue.ResolutionNote = null;
        issue.ResolvedByUserId = null;
        issue.ResolvedAt = null;
        await context.SaveChangesAsync(cancellationToken);

        await events.NotifyReporterAsync(issue, cancellationToken);
        return await reader.ToDtoAsync(issue, cancellationToken);
    }
}
