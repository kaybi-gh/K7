using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Helpers;

/// <summary>
/// Keeps the sidecar subtitle tracks of already indexed videos in step with their folder.
/// A subtitle file added or removed next to a video does not change the video itself, so the
/// scan would otherwise never probe that video again.
/// </summary>
internal static class SidecarSubtitleTrackSync
{
    /// <summary>
    /// Replaces the sidecar tracks of the given videos when the subtitle files found by the
    /// scan differ from the stored ones. Videos without metadata are left to their probe.
    /// </summary>
    /// <returns>Ids of the indexed files whose tracks changed.</returns>
    public static async Task<IReadOnlyList<Guid>> SyncAsync(
        IApplicationDbContext context,
        Guid libraryId,
        IReadOnlyCollection<(Guid IndexedFileId, string Path, IReadOnlyList<string> SidecarPaths)> videos,
        CancellationToken cancellationToken)
    {
        if (videos.Count == 0)
            return [];

        var storedTracks = await (
                from track in context.FileTracks.OfType<SubtitleFileTrack>()
                join metadata in context.FileMetadatas on track.VideoFileMetadataId equals (Guid?)metadata.Id
                join file in context.IndexedFiles on metadata.IndexedFileId equals file.Id
                where file.LibraryId == libraryId && track.Source == SubtitleTrackSource.Sidecar
                select new { Track = track, IndexedFileId = file.Id })
            .ToListAsync(cancellationToken);

        var storedByFileId = storedTracks.ToLookup(x => x.IndexedFileId, x => x.Track);

        var outdated = videos
            .Where(video => !storedByFileId[video.IndexedFileId]
                .Select(track => track.ExternalPath!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
                .SetEquals(video.SidecarPaths))
            .ToList();
        if (outdated.Count == 0)
            return [];

        var outdatedIds = outdated.Select(video => video.IndexedFileId).ToList();
        var metadataIdsByFileId = await context.FileMetadatas
            .AsNoTracking()
            .Where(metadata => outdatedIds.Contains(metadata.IndexedFileId))
            .Select(metadata => new { metadata.Id, metadata.IndexedFileId })
            .ToDictionaryAsync(x => x.IndexedFileId, x => x.Id, cancellationToken);

        var changedIds = new List<Guid>();
        foreach (var video in outdated)
        {
            if (!metadataIdsByFileId.TryGetValue(video.IndexedFileId, out var metadataId))
                continue;

            context.FileTracks.RemoveRange(storedByFileId[video.IndexedFileId]);

            foreach (var track in SidecarSubtitleFiles.BuildTracks(video.Path, video.SidecarPaths))
            {
                track.VideoFileMetadataId = metadataId;
                context.FileTracks.Add(track);
            }

            changedIds.Add(video.IndexedFileId);
        }

        await context.SaveChangesAsync(cancellationToken);
        return changedIds;
    }
}
