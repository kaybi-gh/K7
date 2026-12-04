using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTasksBatch;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Features.Medias.Commands.CreateMedia;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Commands.RestartMusicAlbumIdentification;

/// <summary>
/// Hands an album back to the automatic identification: a decision settled by an administrator
/// (picked candidate or "left unmatched") is dropped and the files of the album go through the
/// identification again, as a library rematch does for a whole library. Returns the number of
/// queued tasks.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record RestartMusicAlbumIdentificationCommand(Guid AlbumId) : IRequest<int>;

public class RestartMusicAlbumIdentificationCommandHandler(
    IApplicationDbContext context,
    ISender sender,
    OrphanIndexedFileFixBuilder orphanIndexedFileFixBuilder,
    IMediaLibraryAvailabilityService mediaLibraryAvailabilityService,
    IMediaQueryCacheInvalidator cacheInvalidator,
    ILogger<RestartMusicAlbumIdentificationCommandHandler> logger)
    : IRequestHandler<RestartMusicAlbumIdentificationCommand, int>
{
    public async Task<int> Handle(RestartMusicAlbumIdentificationCommand request, CancellationToken cancellationToken)
    {
        var album = await context.Medias
            .OfType<MusicAlbum>()
            .FirstOrDefaultAsync(a => a.Id == request.AlbumId, cancellationToken);

        Guard.Against.NotFound(request.AlbumId, album);

        var trackIds = context.Medias
            .OfType<MusicTrack>()
            .Where(t => t.AlbumId == album.Id)
            .Select(t => t.Id);
        var files = await context.IndexedFiles
            .Where(f => f.MediaId != null && trackIds.Contains(f.MediaId.Value))
            .ToListAsync(cancellationToken);

        // No local file (album known only through a peer server): nothing to identify from.
        if (files.Count == 0)
            return 0;

        // Not null: a null confidence reads as a legacy, trusted identity. The provider ids stay
        // until the new pass decides: it replaces them on a match and removes them when the
        // album no longer matches anything.
        album.IdentificationSource = MusicIdentificationSource.None;
        album.IdentificationConfidence = MusicIdentificationConfidence.None;
        album.IdentificationScore = null;
        album.IdentificationReviewReason = null;
        album.IdentificationCandidates = null;

        var fileIds = files.Select(f => f.Id).ToList();
        await CancelPendingCreateMediaAsync(fileIds, cancellationToken);

        var formerMediaIdsByIndexedFileId = new Dictionary<Guid, Guid>();
        foreach (var file in files)
        {
            formerMediaIdsByIndexedFileId[file.Id] = file.MediaId!.Value;
            file.MediaId = null;
        }

        await context.SaveChangesAsync(cancellationToken);

        // Detach is committed. Finish enqueue without honouring cancellation so a timeout cannot
        // leave the files orphaned with no CreateMedia work queued.
        var enqueueToken = CancellationToken.None;

        foreach (var libraryId in files.Select(f => f.LibraryId).Distinct())
            await mediaLibraryAvailabilityService.RebuildForLibraryAsync(libraryId, enqueueToken);

        cacheInvalidator.InvalidateAll();

        var tasks = await orphanIndexedFileFixBuilder.BuildCreateMediaTasksAsync(
            fileIds,
            enqueueToken,
            BackgroundTaskTriggeredBy.User,
            formerMediaIdsByIndexedFileId);

        if (tasks.Count > 0)
            await sender.Send(new CreateBackgroundTasksBatchCommand(tasks), enqueueToken);

        logger.LogInformation(
            "Restart identification of album {AlbumId}: detached {DetachedCount} files, queued {TaskCount} CreateMedia tasks",
            album.Id,
            files.Count,
            tasks.Count);

        return tasks.Count;
    }

    private async Task CancelPendingCreateMediaAsync(IReadOnlyList<Guid> indexedFileIds, CancellationToken cancellationToken)
    {
        var createMediaName = nameof(CreateMediaCommand);
        var staleTasks = await context.BackgroundTasks
            .Where(t => t.Name == createMediaName
                && (t.Status == BackgroundTaskStatus.Pending
                    || t.Status == BackgroundTaskStatus.WaitingForRetry)
                && t.TargetEntityId.HasValue
                && indexedFileIds.Contains(t.TargetEntityId.Value))
            .ToListAsync(cancellationToken);

        foreach (var task in staleTasks)
        {
            BackgroundTaskFailure.MarkCancelled(task);
            task.ErrorDetails = "Superseded by album identification restart";
        }
    }
}
