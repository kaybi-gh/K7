using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.MediaRequests.EventHandlers;

/// <summary>
/// An episode was watched, played to the end or marked by hand: a series followed while watched
/// may need its next season. <see cref="SerieFollowService.OnWatchedAsync"/> never fails the
/// play or the mark.
/// </summary>
public class SerieWatchingFollowEventHandler(SerieFollowService follows)
    : INotificationHandler<MediaPlaybackCompletedEvent<SerieEpisode>>, INotificationHandler<SerieEpisodesWatchedEvent>
{
    public Task Handle(MediaPlaybackCompletedEvent<SerieEpisode> notification, CancellationToken cancellationToken) =>
        follows.OnWatchedAsync(notification.Session.UserId, notification.Media.SerieId, cancellationToken);

    public Task Handle(SerieEpisodesWatchedEvent notification, CancellationToken cancellationToken) =>
        follows.OnWatchedAsync(notification.UserId, notification.SerieId, cancellationToken);
}
