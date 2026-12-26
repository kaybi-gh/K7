using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.IndexedFiles.Queries.GetStreamUri;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using Microsoft.Extensions.Caching.Memory;

namespace K7.Server.Application.Common;

public interface IVideoTranscodingPolicy
{
    /// <summary>Both the library and the current user allow re-encoding the picture.</summary>
    Task<bool> IsAllowedAsync(Guid libraryId, CancellationToken cancellationToken = default);

    Task<bool> IsAllowedByLibraryAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Always true without an account of this server: linked servers only follow the library setting.
    /// </summary>
    Task<bool> IsAllowedForCurrentUserAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Applies <see cref="Library.TranscodingEnabled"/> and <see cref="Capability.CanTranscode"/>: when one
/// of them is off, the picture is never re-encoded. Direct Play, transmuxing and audio conversion stay
/// available.
/// </summary>
public sealed class VideoTranscodingPolicy(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    IBoundedMemoryCache cache) : IVideoTranscodingPolicy
{
    // Asked for every encoded segment.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    public async Task<bool> IsAllowedAsync(Guid libraryId, CancellationToken cancellationToken = default) =>
        await IsAllowedByLibraryAsync(libraryId, cancellationToken)
        && await IsAllowedForCurrentUserAsync(cancellationToken);

    public Task<bool> IsAllowedByLibraryAsync(Guid libraryId, CancellationToken cancellationToken = default) =>
        RememberAsync(
            $"video-transcoding:library:{libraryId:N}",
            async () => await context.Libraries
                .AsNoTracking()
                .Where(library => library.Id == libraryId)
                .Select(library => (bool?)library.TranscodingEnabled)
                .FirstOrDefaultAsync(cancellationToken) ?? true);

    public async Task<bool> IsAllowedForCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        if (await currentUser.GetIdAsync(cancellationToken) is not { } userId)
            return true;

        return await RememberAsync(
            $"video-transcoding:user:{userId:N}",
            () => UserCapabilityEvaluator.HasAsync(
                context, identityService, userId, Capability.CanTranscode, cancellationToken));
    }

    private async Task<bool> RememberAsync(string key, Func<Task<bool>> check) =>
        await cache.GetOrCreateAsync(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            entry.Size = MemoryCacheExtensions.EntrySize;
            return check();
        });

    /// <summary>
    /// Negotiates a video stream within the policy. A bitmap subtitle that would be burned in is
    /// dropped when the video plays without it.
    /// </summary>
    /// <exception cref="MediaNotReadyException">Only the keyframe grid is missing: a copy will work soon.</exception>
    /// <exception cref="VideoTranscodingDisabledException">The device cannot play the video without an encode.</exception>
    public static (IndexedFileStreamUri Uri, StreamDecisionDto Decision, int? SubtitleTrackIndex) Negotiate(
        Device device,
        IndexedFile indexedFile,
        VideoFileMetadata metadata,
        GetStreamUriQuery query,
        bool hlsSegmentsAvailable,
        int? subtitleTrackIndex,
        bool transcodingAllowed)
    {
        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, query, hlsSegmentsAvailable, subtitleTrackIndex);

        if (transcodingAllowed)
            return (uri, decision, subtitleTrackIndex);

        if (decision is { Mode: PlaybackMode.Transcode, IsSubtitleBurnIn: true })
        {
            subtitleTrackIndex = null;
            (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
                device, indexedFile, metadata, query, hlsSegmentsAvailable, subtitleTrackIndex: null);
        }

        if (decision.Mode != PlaybackMode.Transcode)
            return (uri with { VideoTranscodingAllowed = false }, decision, subtitleTrackIndex);

        if (decision.Reason.HasFlag(TranscodeReason.HlsSegmentsUnavailable)
            && !GetStreamUriQueryHandler.ForcesWindowsHlsEncode(device))
        {
            throw new MediaNotReadyException(indexedFile.Id);
        }

        throw new VideoTranscodingDisabledException();
    }
}
