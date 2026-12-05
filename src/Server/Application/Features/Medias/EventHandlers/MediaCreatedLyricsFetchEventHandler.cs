using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Medias.EventHandlers;

/// <summary>
/// Queues an online lyrics lookup when a track without lyrics is created in a library that has
/// automatic lyrics download turned on.
/// </summary>
/// <remarks>
/// The task is polish work, so it runs once identification and the metadata refresh of the scan
/// have drained: the lookup then uses the corrected title, artist and album.
/// </remarks>
public class MediaCreatedLyricsFetchEventHandler(
    ISender sender,
    IApplicationDbContext context) : INotificationHandler<MediaCreatedEvent>
{
    public async Task Handle(MediaCreatedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Media is not MusicTrack track || track.IsRemoteOrigin)
            return;

        // Tags or a sidecar file already gave lyrics.
        if (!string.IsNullOrWhiteSpace(track.Lyrics) || !string.IsNullOrWhiteSpace(track.LyricsLrc))
            return;

        var enabled = await context.Libraries
            .AsNoTracking()
            .AnyAsync(
                l => l.LyricsDownloadEnabled
                    && l.LyricsAutoDownloadEnabled
                    && context.IndexedFiles.Any(f => f.MediaId == track.Id && f.LibraryId == l.Id),
                cancellationToken);
        if (!enabled)
            return;

        await sender.Send(new CreateBackgroundTaskCommand
        {
            Request = new FetchTrackLyricsCommand { MediaId = track.Id },
            TargetEntityId = track.Id,
            TargetEntityTypeName = nameof(MusicTrack),
            Lane = BackgroundTaskLane.Metadata,
            MetadataProviderName = MetadataProviderNames.LrcLib,
            WorkClass = BackgroundTaskWorkClass.Polish,
            TriggeredBy = BackgroundTaskTriggeredBy.System,
            MaxAttempts = 1
        }, cancellationToken);
    }
}
