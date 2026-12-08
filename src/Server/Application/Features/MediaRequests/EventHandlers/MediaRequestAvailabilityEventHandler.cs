using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.EventHandlers;

/// <summary>
/// A title gets its provider identifiers when its metadata is read: that is when a request for
/// it can be matched, and a watchlist can learn that it arrived. A failure here must never fail
/// the metadata refresh.
/// </summary>
public class MediaRequestAvailabilityEventHandler(
    MediaRequestAvailabilityService availability,
    MediaRequestEventPublisher events,
    ILogger<MediaRequestAvailabilityEventHandler> logger)
    : INotificationHandler<MediaMetadataRefreshedEvent>, INotificationHandler<LibraryScanCompletedEvent>
{
    public async Task Handle(MediaMetadataRefreshedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Media is not (Movie or Serie or SerieEpisode or MusicAlbum or MusicArtist))
            return;

        // Only the requests and the watchlist entries about this title are read here: a scan
        // refreshes many titles, and its end checks all of them once.
        await CloseRequestsAsync(ct => availability.CloseArrivedAsync(notification.Media, ct), cancellationToken);
        await events.AnnounceWatchlistArrivalsAsync(notification.Media, cancellationToken);
    }

    public async Task Handle(LibraryScanCompletedEvent notification, CancellationToken cancellationToken)
    {
        await CloseRequestsAsync(availability.CloseArrivedAsync, cancellationToken);
        await events.AnnounceWatchlistArrivalsAsync(cancellationToken);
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
