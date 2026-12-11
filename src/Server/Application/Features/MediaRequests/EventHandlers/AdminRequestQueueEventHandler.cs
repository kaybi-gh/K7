using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.EventHandlers;

/// <summary>
/// Tells the connected administrators that what waits for them changed: a request came in or
/// was decided, a problem was reported or closed. Their clients then read the number again.
/// A failure here must never fail what raised the event.
/// </summary>
public class AdminRequestQueueEventHandler(
    IMediaRequestNotifier notifier,
    ILogger<AdminRequestQueueEventHandler> logger)
    : INotificationHandler<MediaRequestPendingEvent>,
        INotificationHandler<MediaRequestApprovedEvent>,
        INotificationHandler<MediaRequestDeclinedEvent>,
        INotificationHandler<MediaIssueOpenedEvent>,
        INotificationHandler<MediaIssueClosedEvent>
{
    public Task Handle(MediaRequestPendingEvent notification, CancellationToken cancellationToken) => NotifyAsync(cancellationToken);

    public Task Handle(MediaRequestApprovedEvent notification, CancellationToken cancellationToken) => NotifyAsync(cancellationToken);

    public Task Handle(MediaRequestDeclinedEvent notification, CancellationToken cancellationToken) => NotifyAsync(cancellationToken);

    public Task Handle(MediaIssueOpenedEvent notification, CancellationToken cancellationToken) => NotifyAsync(cancellationToken);

    public Task Handle(MediaIssueClosedEvent notification, CancellationToken cancellationToken) => NotifyAsync(cancellationToken);

    private async Task NotifyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await notifier.NotifyAdminRequestQueueChangedAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The administrators could not be told that their queue of requests changed");
        }
    }
}
