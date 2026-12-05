using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using K7.Shared.Dtos;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;

/// <summary>
/// Returns the lyrics of a track, looking them up online once when the track has none.
/// The result is stored on the track, so later calls do not reach the provider.
/// </summary>
public record FetchTrackLyricsCommand : IRequest<TrackLyricsDto>
{
    /// <summary>How long a lookup that found nothing is trusted before the provider is asked again.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromDays(30);

    public required Guid MediaId { get; init; }

    /// <summary>
    /// True when a user asked for the lyrics: the track must be visible to that user.
    /// Background tasks run without a user and leave it off.
    /// </summary>
    public bool EnforceUserAccess { get; init; }
}

public class FetchTrackLyricsCommandHandler(
    IApplicationDbContext context,
    ILyricsProvider lyricsProvider,
    IMediaAccessGuard accessGuard,
    IMediaQueryCacheInvalidator cacheInvalidator,
    ILogger<FetchTrackLyricsCommandHandler> logger)
    : IRequestHandler<FetchTrackLyricsCommand, TrackLyricsDto>
{
    public async Task<TrackLyricsDto> Handle(FetchTrackLyricsCommand request, CancellationToken cancellationToken)
    {
        if (request.EnforceUserAccess)
            await accessGuard.EnsureAccessAsync(request.MediaId, cancellationToken);

        var track = await context.Medias
            .OfType<MusicTrack>()
            .Include(t => t.Artist)
            .Include(t => t.Album)
                .ThenInclude(a => a.Artist)
            .Include(t => t.IndexedFiles)
                .ThenInclude(f => f.FileMetadata)
            .FirstOrDefaultAsync(t => t.Id == request.MediaId, cancellationToken);

        Guard.Against.NotFound(request.MediaId, track);

        if (!NeedsLookup(track) || !await IsDownloadEnabledAsync(track, cancellationToken))
            return ToDto(track);

        var query = BuildQuery(track);
        if (query is null)
            return ToDto(track);

        ExternalLyrics? lyrics;
        try
        {
            lyrics = await lyricsProvider.FindAsync(query, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The provider is unreachable: do not record a miss, the next request tries again.
            logger.LogWarning(ex, "Lyrics lookup failed for track {TrackId}", track.Id);
            return ToDto(track);
        }

        var changed = false;
        if (lyrics is not null)
        {
            if (!track.IsFieldLocked(nameof(MusicTrack.Lyrics))
                && string.IsNullOrWhiteSpace(track.Lyrics)
                && !string.IsNullOrWhiteSpace(lyrics.PlainLyrics))
            {
                track.Lyrics = lyrics.PlainLyrics;
                changed = true;
            }

            if (!track.IsFieldLocked(nameof(MusicTrack.LyricsLrc))
                && string.IsNullOrWhiteSpace(track.LyricsLrc)
                && !string.IsNullOrWhiteSpace(lyrics.SyncedLyrics))
            {
                track.LyricsLrc = lyrics.SyncedLyrics;
                changed = true;
            }
        }

        track.LyricsFetchAttemptedAt = DateTimeOffset.UtcNow;
        await context.SaveChangesAsync(cancellationToken);

        if (changed)
            cacheInvalidator.InvalidateAll();

        return ToDto(track);
    }

    /// <summary>
    /// Online lyrics are a library capability. Checked here too, and not only when a task is
    /// queued: it may have been turned off since.
    /// </summary>
    private Task<bool> IsDownloadEnabledAsync(MusicTrack track, CancellationToken cancellationToken)
    {
        var libraryIds = track.IndexedFiles.Select(f => f.LibraryId).Distinct().ToList();
        return context.Libraries
            .AsNoTracking()
            .AnyAsync(l => libraryIds.Contains(l.Id) && l.LyricsDownloadEnabled, cancellationToken);
    }

    /// <summary>
    /// A lookup only fills a track that has no lyrics at all: local tags, a sidecar file and
    /// manual edits always win, and a locked field is never written.
    /// </summary>
    private static bool NeedsLookup(MusicTrack track)
    {
        if (track.IsRemoteOrigin)
            return false;

        if (!string.IsNullOrWhiteSpace(track.Lyrics) || !string.IsNullOrWhiteSpace(track.LyricsLrc))
            return false;

        if (track.IsFieldLocked(nameof(MusicTrack.Lyrics)) && track.IsFieldLocked(nameof(MusicTrack.LyricsLrc)))
            return false;

        return track.LyricsFetchAttemptedAt is null
            || track.LyricsFetchAttemptedAt < DateTimeOffset.UtcNow - FetchTrackLyricsCommand.RetryInterval;
    }

    private static LyricsSearchQuery? BuildQuery(MusicTrack track)
    {
        var artistName = track.Artist?.Title ?? track.Album?.Artist?.Title;
        if (string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(artistName))
            return null;

        var duration = track.IndexedFiles
            .Select(f => f.FileMetadata)
            .OfType<AudioFileMetadata>()
            .Select(m => (TimeSpan?)m.Duration)
            .FirstOrDefault(d => d > TimeSpan.Zero);

        return new LyricsSearchQuery
        {
            TrackName = track.Title,
            ArtistName = artistName,
            AlbumName = track.Album?.Title,
            Duration = duration
        };
    }

    private static TrackLyricsDto ToDto(MusicTrack track) => new()
    {
        Lyrics = string.IsNullOrWhiteSpace(track.Lyrics) ? null : track.Lyrics,
        LyricsLrc = string.IsNullOrWhiteSpace(track.LyricsLrc) ? null : track.LyricsLrc
    };
}
