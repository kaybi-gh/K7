using K7.Server.Application.Features.Collections.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.EventHandlers;

/// <summary>
/// A title gets its provider identifiers when its metadata is read: that is when a request for
/// it can be matched, and a wish can become the media. A failure here must never fail
/// the metadata refresh.
/// </summary>
public class MediaRequestAvailabilityEventHandler(
    MediaRequestAvailabilityService availability,
    MediaRequestEventPublisher events,
    WishArrivalService wishes,
    ILogger<MediaRequestAvailabilityEventHandler> logger)
    : INotificationHandler<MediaMetadataRefreshedEvent>, INotificationHandler<LibraryScanCompletedEvent>
{
    public async Task Handle(MediaMetadataRefreshedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Media is not (Movie or Serie or SerieEpisode or MusicAlbum or MusicArtist))
            return;

        // Only the requests and the wishes about this title are read here: a scan
        // refreshes many titles, and its end checks all of them once.
        await CloseRequestsAsync(ct => availability.CloseArrivedAsync(notification.Media, ct), cancellationToken);
        await wishes.CheckAsync(notification.Media, cancellationToken);
    }

    public async Task Handle(LibraryScanCompletedEvent notification, CancellationToken cancellationToken)
    {
        await CloseRequestsAsync(availability.CloseArrivedAsync, cancellationToken);
        await wishes.CheckAsync(cancellationToken);
    }

    private async Task CloseRequestsAsync(
        Func<CancellationToken, Task<IReadOnlyList<MediaRequest>>> close, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var request in await close(cancellationToken))
                await events.PublishAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Media requests could not be matched with the catalog");
        }
    }
}
