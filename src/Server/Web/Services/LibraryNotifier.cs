using K7.Server.Application.Common.Interfaces;
using K7.Server.Web.Endpoints.Hubs;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace K7.Server.Web.Services;

internal sealed class LibraryNotifier(
    IHubContext<K7Hub, IK7HubClient> hubContext,
    MediaNotificationBatcher batcher,
    LibraryEventSender sender,
    IMediaQueryCacheInvalidator cacheInvalidator,
    ILogger<LibraryNotifier> logger) : ILibraryNotifier
{
    public Task NotifyMediaAddedAsync(Guid mediaId, string? title, string mediaType, Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Enqueuing MediaAdded: {MediaId} '{Title}' ({MediaType}) library {LibraryId}", mediaId, title, mediaType, libraryId);
        batcher.Enqueue(new MediaBatchItem
        {
            MediaId = mediaId,
            Title = title,
            MediaType = mediaType,
            LibraryId = libraryId
        });
        return Task.CompletedTask;
    }

    public Task NotifyMediaBatchAddedAsync(List<MediaBatchItem> items, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Broadcasting MediaBatchAdded: {Count} items", items.Count);
        return sender.SendBatchAsync(items, cancellationToken);
    }

    public Task NotifyMediaMetadataRefreshedAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Broadcasting MediaMetadataRefreshed: {MediaId}", mediaId);
        return sender.SendToMediaAsync(mediaId, client => client.ReceiveMediaMetadataRefreshed(mediaId), cancellationToken);
    }

    public Task NotifyMediaPicturesUpdatedAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        cacheInvalidator.InvalidateAll();
        logger.LogDebug("Broadcasting MediaPicturesUpdated: {MediaId}", mediaId);
        return sender.SendToMediaAsync(mediaId, client => client.ReceiveMediaPicturesUpdated(mediaId), cancellationToken);
    }

    public async Task NotifyPersonPicturesUpdatedAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        cacheInvalidator.InvalidateAll();
        logger.LogDebug("Broadcasting PersonPicturesUpdated: {PersonId}", personId);
        // Persons are not library rows. The payload is an id, with no title.
        await hubContext.Clients.All.ReceivePersonPicturesUpdated(personId);
    }

    public Task NotifyMediaIndexedFilesUpdatedAsync(Guid mediaId, Guid libraryId, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Broadcasting MediaIndexedFilesUpdated: {MediaId} in library {LibraryId}", mediaId, libraryId);
        return sender.SendToLibraryAsync(
            libraryId,
            client => client.ReceiveMediaIndexedFilesUpdated(mediaId, libraryId),
            cancellationToken);
    }

    public Task NotifyLibraryScanCompletedAsync(
        Guid libraryId,
        int addedCount,
        int skippedCount,
        int inaccessiblePathCount,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Broadcasting LibraryScanCompleted: library {LibraryId}, {AddedCount} added, {SkippedCount} skipped, {InaccessiblePathCount} inaccessible",
            libraryId,
            addedCount,
            skippedCount,
            inaccessiblePathCount);
        return sender.SendToLibraryAsync(
            libraryId,
            client => client.ReceiveLibraryScanCompleted(libraryId, addedCount, skippedCount, inaccessiblePathCount),
            cancellationToken);
    }

    public Task NotifyLibraryScanProgressAsync(
        Guid libraryId,
        int processed,
        int total,
        string phase,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Broadcasting LibraryScanProgress: library {LibraryId}, {Processed}/{Total}, phase {Phase}",
            libraryId,
            processed,
            total,
            phase);
        return sender.SendToLibraryAsync(
            libraryId,
            client => client.ReceiveLibraryScanProgress(libraryId, processed, total, phase),
            cancellationToken);
    }
}
