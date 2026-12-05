using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTasksBatch;
using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Libraries.Commands.QueueLibraryLyricsFetch;

/// <summary>
/// Queues an online lyrics lookup for every track of a music library that has no lyrics yet.
/// Used when automatic download is turned on for a library that already has tracks, and as a
/// one-off catch-up when it is off. Queues nothing when the library has online lyrics turned off.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record QueueLibraryLyricsFetchCommand(Guid LibraryId) : IRequest<int>;

public class QueueLibraryLyricsFetchCommandHandler(
    IApplicationDbContext context,
    ISender sender,
    ILogger<QueueLibraryLyricsFetchCommandHandler> logger)
    : IRequestHandler<QueueLibraryLyricsFetchCommand, int>
{
    public async Task<int> Handle(QueueLibraryLyricsFetchCommand request, CancellationToken cancellationToken)
    {
        var library = await context.Libraries
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == request.LibraryId, cancellationToken);

        Guard.Against.NotFound(request.LibraryId, library);

        if (library.MediaType != LibraryMediaType.Music || !library.LyricsDownloadEnabled)
            return 0;

        var retryBefore = DateTimeOffset.UtcNow - FetchTrackLyricsCommand.RetryInterval;

        var trackIds = await context.Medias
            .AsNoTracking()
            .OfType<MusicTrack>()
            .Where(t => t.PeerServerId == null
                && (t.Lyrics == null || t.Lyrics == "")
                && (t.LyricsLrc == null || t.LyricsLrc == "")
                && (t.LyricsFetchAttemptedAt == null || t.LyricsFetchAttemptedAt < retryBefore)
                && t.IndexedFiles.Any(f => f.LibraryId == library.Id))
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        if (trackIds.Count == 0)
            return 0;

        var items = trackIds.Select(trackId => LyricsFetchTask.CreateBatchItem(trackId, BackgroundTaskTriggeredBy.User)).ToList();

        await sender.Send(new CreateBackgroundTasksBatchCommand(items), cancellationToken);

        logger.LogInformation(
            "Queued lyrics lookup for {Count} tracks in library {LibraryId}",
            trackIds.Count,
            library.Id);

        return trackIds.Count;
    }
}

/// <summary>Shape of the background task that looks up the lyrics of one track.</summary>
public static class LyricsFetchTask
{
    public static CreateBackgroundTasksBatchItem CreateBatchItem(Guid trackId, BackgroundTaskTriggeredBy triggeredBy) => new()
    {
        Request = new FetchTrackLyricsCommand { MediaId = trackId },
        TargetEntityId = trackId,
        TargetEntityTypeName = nameof(MusicTrack),
        // Pacing is owned by the outbound rate limiter of the provider host.
        Lane = BackgroundTaskLane.Metadata,
        MetadataProviderName = MetadataProviderNames.LrcLib,
        WorkClass = BackgroundTaskWorkClass.Polish,
        TriggeredBy = triggeredBy,
        MaxAttempts = 1
    };
}
