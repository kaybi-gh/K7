using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Helpers;

/// <summary>Leaves the current episode and plays the next one, for the Blazor video player.</summary>
public static class NextEpisodeLauncher
{
    public static async Task PlayAsync(
        Guid nextEpisodeId,
        Guid? serieId,
        string? stillUrl,
        IPlayerService player,
        PlaybackProgressTracker progressTracker,
        IMediaService mediaService,
        IFeatureAccessService featureAccess,
        CancellationToken cancellationToken = default)
    {
        progressTracker.StopTracking();

        var episodeMedia = await mediaService.GetMediaAsync(nextEpisodeId, cancellationToken);
        if (episodeMedia is not SerieEpisodeDto episodeDto)
            return;

        var indexedFile = episodeDto.IndexedFiles?.FirstOrDefault();
        if (indexedFile?.FileMetadata is not VideoFileMetadataDto videoMetadata)
            return;

        progressTracker.StartTracking(
            nextEpisodeId,
            await featureAccess.HasCapabilityAsync(Capability.CanReportPlaybackProgress),
            serieId,
            indexedFile.Id);

        // Same as Play: no track indexes. The server applies serie memory or user preferences.
        await player.PlayIndexedFileAsync(
            indexedFile.Id,
            videoMetadata.AudioTracks ?? [],
            videoMetadata.SubtitleTracks,
            videoResolution: videoMetadata.VideoResolution,
            thumbnailsUrl: videoMetadata.Thumbnails?.Uri?.ToString(),
            mediaId: nextEpisodeId,
            title: VideoPlayerTitleHelper.FormatEpisode(episodeDto),
            coverUrl: stillUrl,
            chapters: videoMetadata.Chapters,
            durationSeconds: videoMetadata.Duration.TotalSeconds,
            libraryId: indexedFile.LibraryId,
            filePath: indexedFile.Path,
            originalLanguage: player.Source.OriginalLanguage,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Call before leaving an episode during its credits. The playhead moves to the end, so the last
    /// progress report marks the episode as watched whatever the length of the credits, like
    /// <see cref="SkipSegmentPresenter.EndPlaybackAfterOutroSkip"/>. Tracking stops before the pause:
    /// the credits are over, they are not paused.
    /// </summary>
    public static void LeaveDuringCredits(IPlayerService player, PlaybackProgressTracker progressTracker)
    {
        if (player.Duration > 0)
            player.CurrentTime = player.Duration;

        progressTracker.StopTracking();
        player.Pause();
    }
}
