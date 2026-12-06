using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Helpers;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Features.IndexedFiles.Queries.GetHlsSubtitleStreamSegment;

public static class GetHlsSubtitleStreamSegmentQueryUriBuilder
{
    public const string Route = "{id}/hls-stream/subtitles/{subtitleTrackIndex}/segments/{segmentNumber}.vtt";

    public static string Build(Guid id, int subtitleTrackIndex, int segmentNumber) => Route
        .Replace("{id}", $"{id}")
        .Replace("{subtitleTrackIndex}", $"{subtitleTrackIndex}")
        .Replace("{segmentNumber}", segmentNumber.ToString());

    public static string BuildPlaylistRelativePath(int segmentNumber) =>
        $"segments/{segmentNumber}.vtt";
}

public record GetHlsSubtitleStreamSegmentQuery(
    Guid Id,
    int SubtitleTrackIndex,
    int SegmentNumber,
    Guid StreamSessionId) : IRequest<HttpContentResult>;

public class GetHlsSubtitleStreamSegmentQueryHandler : IRequestHandler<GetHlsSubtitleStreamSegmentQuery, HttpContentResult>
{
    private const int SubtitleSegmentDurationSeconds = 30;

    private readonly IApplicationDbContext _context;
    private readonly IMediaAccessGuard _accessGuard;
    private readonly IMediaTranscoder _mediaTranscoder;
    private readonly ILogger<GetHlsSubtitleStreamSegmentQueryHandler> _logger;
    private readonly PathsConfiguration _paths;

    public GetHlsSubtitleStreamSegmentQueryHandler(
        IApplicationDbContext context,
        IMediaAccessGuard accessGuard,
        IMediaTranscoder mediaTranscoder,
        ILogger<GetHlsSubtitleStreamSegmentQueryHandler> logger,
        IOptions<PathsConfiguration> pathsOptions)
    {
        _context = context;
        _accessGuard = accessGuard;
        _mediaTranscoder = mediaTranscoder;
        _logger = logger;
        _paths = pathsOptions.Value;
        if (_paths.Transcoding is null)
            throw new InvalidOperationException("Transcoding path not configured");
    }

    public async Task<HttpContentResult> Handle(GetHlsSubtitleStreamSegmentQuery query, CancellationToken cancellationToken)
    {
        await _accessGuard.EnsureAccessByIndexedFileAsync(query.Id, cancellationToken);

        var entity = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken);

        Guard.Against.NotFound(query.Id, entity);
        Guard.Against.NullOrEmpty(entity.Path);
        Guard.Against.Null(entity.FileMetadata);

        var file = new FileInfo(entity.Path);
        if (!file.Exists)
            return new EmptyHttpContentResult(404);

        var startTimeSeconds = query.SegmentNumber * SubtitleSegmentDurationSeconds;
        var endTimeSeconds = startTimeSeconds + SubtitleSegmentDurationSeconds;

        var externalTrack = await HlsSubtitleVttExtractor.FindExternalTrackAsync(
            _context, entity.FileMetadata.Id, query.SubtitleTrackIndex, cancellationToken);

        var vttCachePath = externalTrack is null
            ? HlsSubtitleVttExtractor.FindReadyPath(_paths, entity.Id, query.SubtitleTrackIndex)
            : null;
        string? sourceVtt;
        if (externalTrack is not null)
        {
            sourceVtt = await HlsSubtitleVttExtractor.ReadExternalAsync(
                _mediaTranscoder, _paths.Transcoding, entity.Id, externalTrack, _logger, cancellationToken);
            if (sourceVtt is null)
                return new EmptyHttpContentResult(404);
        }
        else if (vttCachePath is not null)
        {
            sourceVtt = await File.ReadAllTextAsync(vttCachePath, cancellationToken);
        }
        else
        {
            _logger.LogDebug(
                "Subtitle VTT cache miss for track {Track} - extract in background, not blocking A/V",
                query.SubtitleTrackIndex);
            HlsSubtitleVttExtractor.StartBackgroundExtract(
                _mediaTranscoder,
                entity.Path,
                query.SubtitleTrackIndex,
                await HlsSubtitleVttExtractor.ResolveExtractionPathAsync(
                    _context, _paths, entity, query.SubtitleTrackIndex, cancellationToken),
                _logger);

            // The full extraction reads the whole file. The window around this segment is
            // reached by a seek, so the segment is served long before the track is complete.
            sourceVtt = await HlsSubtitleVttExtractor.ReadWindowAsync(
                _mediaTranscoder,
                entity.Path,
                _paths.Transcoding,
                entity.Id,
                query.SubtitleTrackIndex,
                HlsSubtitleVttExtractor.GetWindowIndex(startTimeSeconds),
                _logger,
                cancellationToken);
        }

        if (sourceVtt is null)
        {
            // Do not return empty 200: ExoPlayer caches that and never shows cues.
            return new TextHttpContentResult(
                "Subtitle extract in progress",
                "text/plain",
                503);
        }

        var segmentVtt = WebVttSegmenter.ExtractSegment(sourceVtt, startTimeSeconds, endTimeSeconds);

        return new TextHttpContentResult(segmentVtt, "text/vtt; charset=utf-8");
    }
}
