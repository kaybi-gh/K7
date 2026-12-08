using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Tells the notification rules what happens to the media requests.
/// A rule that cannot be delivered must never fail the request it is about: nothing thrown
/// here reaches the caller, except a cancellation.
/// </summary>
public sealed class MediaRequestEventPublisher(
    IApplicationDbContext context,
    IDomainEventPublisher publisher,
    ILogger<MediaRequestEventPublisher> logger)
{
    /// <summary>
    /// Publishes the event that matches the status the request has now. Call it after the save.
    /// The albums an artist request brought at once say nothing: the request for the artist
    /// speaks for them. An album a follow asked for later speaks for itself.
    /// </summary>
    public async Task PublishAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        if (request is { ParentRequestId: not null, FromFollow: false })
            return;

        try
        {
            var userName = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == request.UserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);

            await publisher.PublishAsync(Create(request, userName), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about media request {RequestId}", request.Id);
        }
    }

    public static MediaRequestEvent Create(MediaRequest request, string? userName) => request.Status switch
    {
        MediaRequestStatus.Approved => new MediaRequestApprovedEvent(request, userName),
        MediaRequestStatus.Declined => new MediaRequestDeclinedEvent(request, userName),
        MediaRequestStatus.Failed => new MediaRequestFailedEvent(request, userName),
        MediaRequestStatus.Available => new MediaRequestAvailableEvent(request, userName),
        _ => new MediaRequestPendingEvent(request, userName)
    };
}
