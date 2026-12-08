using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaIssues.Services;

/// <summary>
/// Tells the notification rules and the reporter what happens to a problem report: a problem
/// opened goes to the rules (which an administrator sets up), a problem closed goes to the
/// rules and to the connected clients of its reporter. A delivery that fails never fails the
/// action it is about: nothing thrown here reaches the caller, except a cancellation.
/// </summary>
public sealed class MediaIssueEventPublisher(
    IApplicationDbContext context,
    IDomainEventPublisher publisher,
    IMediaRequestNotifier notifier,
    ILogger<MediaIssueEventPublisher> logger)
{
    /// <summary>Publishes the event that matches the status the problem has now. Call it after the save.</summary>
    public async Task PublishAsync(MediaIssue issue, CancellationToken cancellationToken = default)
    {
        try
        {
            var reporter = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == issue.UserId)
                .Select(u => new { u.DisplayName, u.IdentityUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (issue.Status == MediaIssueStatus.Open)
            {
                await publisher.PublishAsync(new MediaIssueOpenedEvent(issue, reporter?.DisplayName), cancellationToken);
                return;
            }

            await publisher.PublishAsync(new MediaIssueClosedEvent(issue, reporter?.DisplayName), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about media issue {IssueId}", issue.Id);
        }
    }

    /// <summary>Tells the connected clients of the reporter that the problem changed, so their list follows.</summary>
    public async Task NotifyReporterAsync(MediaIssue issue, CancellationToken cancellationToken = default)
    {
        try
        {
            var identityUserId = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == issue.UserId)
                .Select(u => u.IdentityUserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (string.IsNullOrEmpty(identityUserId))
                return;

            await notifier.NotifyMediaIssueUpdatedAsync(identityUserId, issue.Id, issue.Status, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Media issue {IssueId} update could not be pushed", issue.Id);
        }
    }
}
