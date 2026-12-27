using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Enums;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Outcome of an episode playback attempt.
/// </summary>
internal enum EpisodePlaybackResult
{
    /// <summary>Playback started.</summary>
    Started,

    /// <summary>No local or remote file is attached to the episode.</summary>
    NotPlayable,

    /// <summary>A local file exists but has not been probed yet, so codecs are unknown.</summary>
    AwaitingProbe
}

internal static class SeriePlaybackHelper
{
    public static bool IsInProgress(LiteSerieEpisodeDto? episode) =>
        episode?.UserState is { IsCompleted: false }
        && (episode.UserState.LastPlaybackPosition >= 1
            || episode.UserState is { ProgressPercentage: >= 1 and < 100 });

    /// <summary>
    /// Episode the series page offers to play. The server resolves it in one request; servers
    /// older than the parameterless next-episode route reject the call, so fall back to
    /// loading every season.
    /// </summary>
    public static async Task<LiteSerieEpisodeDto?> ResolveEpisodeToPlayAsync(
        IMediaService mediaService,
        Guid serieId,
        IReadOnlyList<LiteSerieSeasonDto> seasons,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await mediaService.GetEpisodeToPlayAsync(serieId, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return await ResolveEpisodeToPlayFromSeasonsAsync(mediaService, seasons, cancellationToken);
        }
    }

    private static async Task<LiteSerieEpisodeDto?> ResolveEpisodeToPlayFromSeasonsAsync(
        IMediaService mediaService,
        IReadOnlyList<LiteSerieSeasonDto> seasons,
        CancellationToken cancellationToken)
    {
        return PickEpisodeToPlay(await LoadPlayableEpisodesAsync(mediaService, seasons, cancellationToken));
    }

    /// <summary>
    /// The episode to go on with among these, in their order: the one last left in the middle,
    /// else the first one not watched, else the first one.
    /// </summary>
    public static LiteSerieEpisodeDto? PickEpisodeToPlay(IReadOnlyList<LiteSerieEpisodeDto> episodes)
    {
        var playable = episodes.Where(IsPlayable).ToList();
        return playable
                .Where(IsInProgress)
                .OrderByDescending(e => e.UserState?.LastInteractedAt ?? DateTime.MinValue)
                .FirstOrDefault()
            ?? playable.FirstOrDefault(e => e.UserState?.IsCompleted != true)
            ?? playable.FirstOrDefault();
    }

    public static async Task<EpisodePlaybackResult> PlayEpisodeAsync(
        LiteSerieEpisodeDto episode,
        Guid serieId,
        IMediaService mediaService,
        IPlayerService playerService,
        PlaybackProgressTracker progressTracker,
        IFeatureAccessService featureAccess,
        IFederationService federationService,
        IK7ServerService apiClient,
        bool fromBeginning = false,
        string? originalLanguage = null,
        CancellationToken cancellationToken = default)
    {
        var episodeMedia = await mediaService.GetMediaAsync(episode.Id, cancellationToken, bypassCache: true);
        if (episodeMedia is not SerieEpisodeDto episodeDto)
            return EpisodePlaybackResult.NotPlayable;

        double? startPosition = null;
        if (!fromBeginning
            && await featureAccess.HasCapabilityAsync(Capability.CanResumePlayback)
            && episodeDto.UserState is { LastPlaybackPosition: >= 1, IsCompleted: false })
        {
            startPosition = episodeDto.UserState.LastPlaybackPosition;
        }
        else if (fromBeginning)
        {
            startPosition = 0;
        }

        var indexedFile = episodeDto.IndexedFiles?.FirstOrDefault();
        if (indexedFile is not null)
        {
            var videoMetadata = indexedFile.FileMetadata as VideoFileMetadataDto;
            if (videoMetadata is null)
                return EpisodePlaybackResult.AwaitingProbe;

            progressTracker.StartTracking(
                episode.Id,
                await featureAccess.HasCapabilityAsync(Capability.CanReportPlaybackProgress),
                serieId,
                indexedFile.Id);

            var episodeTitle = VideoPlayerTitleHelper.FormatEpisode(episodeDto);
            var coverUrl = GetEpisodeStillUrl(episode, apiClient);

            try
            {
                await playerService.PlayIndexedFileAsync(
                    indexedFile.Id,
                    videoMetadata.AudioTracks ?? [],
                    videoMetadata.SubtitleTracks,
                    videoResolution: videoMetadata.VideoResolution,
                    thumbnailsUrl: videoMetadata.Thumbnails?.Uri?.ToString(),
                    mediaId: episode.Id,
                    title: episodeTitle,
                    coverUrl: coverUrl,
                    startPosition: startPosition,
                    chapters: videoMetadata.Chapters,
                    durationSeconds: videoMetadata.Duration.TotalSeconds,
                    libraryId: indexedFile.LibraryId,
                    filePath: indexedFile.Path,
                    originalLanguage: originalLanguage);
            }
            catch (Exception ex) when (PlaybackErrorHelper.IsMediaNotReady(ex))
            {
                // Cached metadata said the file was playable, but the server has not probed it yet.
                return EpisodePlaybackResult.AwaitingProbe;
            }

            return EpisodePlaybackResult.Started;
        }

        var remoteFile = episodeDto.RemoteIndexedFiles?.FirstOrDefault();
        if (remoteFile is null)
            return EpisodePlaybackResult.NotPlayable;

        progressTracker.StartTracking(
            episode.Id,
            await featureAccess.HasCapabilityAsync(Capability.CanReportPlaybackProgress),
            serieId);

        var epTitle = VideoPlayerTitleHelper.FormatEpisode(episodeDto);
        var cover = GetEpisodeStillUrl(episode, apiClient);

        var details = await federationService.GetRemoteFileDetailsAsync(remoteFile.Id, cancellationToken);
        var remoteVideoMetadata = details?.FileMetadata as VideoFileMetadataDto;

        await playerService.PlayRemoteIndexedFileAsync(
            remoteFile.Id,
            remoteVideoMetadata?.AudioTracks ?? [],
            remoteVideoMetadata?.SubtitleTracks,
            videoResolution: remoteVideoMetadata?.VideoResolution,
            thumbnailsUrl: remoteVideoMetadata?.Thumbnails?.Uri?.ToString(),
            mediaId: episode.Id,
            title: epTitle,
            coverUrl: cover,
            startPosition: startPosition,
            originalLanguage: originalLanguage);

        return EpisodePlaybackResult.Started;
    }

    private static async Task<List<LiteSerieEpisodeDto>> LoadPlayableEpisodesAsync(
        IMediaService mediaService,
        IReadOnlyList<LiteSerieSeasonDto> seasons,
        CancellationToken cancellationToken)
    {
        var orderedSeasons = seasons
            .OrderBy(s => s.SeasonNumber == 0 ? int.MaxValue : s.SeasonNumber);

        var allEpisodes = new List<LiteSerieEpisodeDto>();
        foreach (var season in orderedSeasons)
        {
            var seasonMedia = await mediaService.GetMediaAsync(season.Id, cancellationToken);
            if (seasonMedia is not SerieSeasonDto seasonDto)
                continue;

            allEpisodes.AddRange((seasonDto.Episodes ?? [])
                .Where(IsPlayable)
                .OrderBy(e => e.EpisodeNumber));
        }

        return allEpisodes;
    }

    public static bool IsPlayable(LiteSerieEpisodeDto episode) =>
        episode.IndexedFileId.HasValue || episode.RemoteIndexedFileId.HasValue;

    private static string? GetEpisodeStillUrl(LiteSerieEpisodeDto episode, IK7ServerService apiClient)
    {
        if (episode.StillImageId is null)
            return null;

        return apiClient.GetAbsoluteUri(
            episode.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;
    }
}
