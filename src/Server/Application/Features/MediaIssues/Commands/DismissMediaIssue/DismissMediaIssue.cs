using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.DismissMediaIssue;

/// <summary>
/// Closes a problem without a change, with an optional note that says why. Only an open problem can be closed
/// (<see cref="MediaIssueErrorCodes.NotOpen"/>). The notification rules and the reporter hear
/// about it.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record DismissMediaIssueCommand(Guid Id, string? Note = null) : IRequest<MediaIssueDto>;

public class DismissMediaIssueCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaIssueReader reader,
    MediaIssueEventPublisher events,
    TimeProvider timeProvider)
    : IRequestHandler<DismissMediaIssueCommand, MediaIssueDto>
{
    public async Task<MediaIssueDto> Handle(DismissMediaIssueCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var issue = await context.MediaIssues.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaIssue));

        if (!issue.IsOpen)
            throw new UnprocessableEntityException(MediaIssueErrorCodes.NotOpen);

        issue.Status = MediaIssueStatus.Dismissed;
        issue.ResolutionNote = string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim();
        issue.ResolvedByUserId = userId;
        issue.ResolvedAt = timeProvider.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken);

        await events.PublishAsync(issue, cancellationToken);
        await events.NotifyReporterAsync(issue, cancellationToken);
        return await reader.ToDtoAsync(issue, cancellationToken);
    }
}
