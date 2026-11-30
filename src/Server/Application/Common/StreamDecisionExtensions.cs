using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.Common;

public static class StreamDecisionExtensions
{
    public static int? GetSubtitleStreamOrdinal(IEnumerable<SubtitleFileTrack> tracks, int absoluteStreamIndex)
    {
        var ordered = tracks.OrderBy(t => t.Index).ToList();
        var idx = ordered.FindIndex(t => t.Index == absoluteStreamIndex);
        return idx >= 0 ? idx : null;
    }

    public static StreamDecisionDto ApplyQualityDownscale(
        StreamDecisionDto? existing,
        VideoResolution targetResolution,
        string? streamVideoCodec,
        string? sourceResolution)
    {
        var baseDecision = existing ?? new StreamDecisionDto
        {
            Mode = PlaybackMode.Transcode,
            Reason = TranscodeReason.None
        };

        var reason = baseDecision.Reason;
        if (reason == TranscodeReason.ContainerNotSupported && baseDecision.Mode == PlaybackMode.Transmux)
            reason = TranscodeReason.None;

        reason |= TranscodeReason.QualityDownscale;

        var targetResolutionString = $"{targetResolution.Width}x{targetResolution.Height}";

        return baseDecision with
        {
            Mode = PlaybackMode.Transcode,
            Reason = reason,
            StreamVideoCodec = streamVideoCodec ?? baseDecision.StreamVideoCodec ?? "h264",
            SourceVideoCodec = baseDecision.SourceVideoCodec,
            SourceResolution = baseDecision.SourceResolution ?? sourceResolution,
            StreamResolution = targetResolutionString
        };
    }

    /// <summary>
    /// The player left the encode rung and is back on the copy. Drop the downscale
    /// flag so the admin card follows the variant that is actually playing.
    /// </summary>
    public static StreamDecisionDto ReleaseQualityDownscale(StreamDecisionDto existing)
    {
        if (!existing.Reason.HasFlag(TranscodeReason.QualityDownscale))
            return existing;

        var reason = existing.Reason & ~TranscodeReason.QualityDownscale;
        var videoStillTranscoded = existing.IsSubtitleBurnIn
            || reason.HasFlag(TranscodeReason.SubtitlesBurnIn)
            || reason.HasFlag(TranscodeReason.VideoCodecNotSupported)
            || reason.HasFlag(TranscodeReason.ResolutionNotSupported)
            || reason.HasFlag(TranscodeReason.HlsSegmentsUnavailable);

        var audioTranscoded = existing.SourceAudioCodec is not null
            && existing.StreamAudioCodec is not null
            && !string.Equals(existing.SourceAudioCodec, existing.StreamAudioCodec, StringComparison.OrdinalIgnoreCase);

        var mode = videoStillTranscoded
            ? PlaybackMode.Transcode
            : audioTranscoded || reason.HasFlag(TranscodeReason.ContainerNotSupported)
                ? PlaybackMode.Transmux
                : PlaybackMode.Direct;

        return existing with
        {
            Mode = mode,
            Reason = reason,
            StreamVideoCodec = videoStillTranscoded
                ? existing.StreamVideoCodec
                : existing.SourceVideoCodec ?? existing.StreamVideoCodec,
            StreamResolution = videoStillTranscoded ? existing.StreamResolution : existing.SourceResolution,
            VideoEncoder = videoStillTranscoded ? existing.VideoEncoder : null,
            IsHardwareAccelerated = videoStillTranscoded ? existing.IsHardwareAccelerated : null
        };
    }

    public static StreamDecisionDto ApplySubtitleBurnIn(StreamDecisionDto? existing, SubtitleFileTrack track)
    {
        var baseDecision = existing ?? new StreamDecisionDto
        {
            Mode = PlaybackMode.Transcode,
            Reason = TranscodeReason.None
        };

        var reason = baseDecision.Reason;
        if (reason == TranscodeReason.ContainerNotSupported && baseDecision.Mode == PlaybackMode.Transmux)
        {
            reason = TranscodeReason.None;
        }

        reason |= TranscodeReason.SubtitlesBurnIn;

        return baseDecision with
        {
            Mode = PlaybackMode.Transcode,
            Reason = reason,
            IsSubtitleBurnIn = true,
            SelectedSubtitleTrackIndex = track.Index,
            SubtitleCodec = track.Codec,
            SubtitleTrackLanguage = track.Language ?? baseDecision.SubtitleTrackLanguage,
            SubtitleTrackTitle = track.Name ?? baseDecision.SubtitleTrackTitle,
            StreamVideoCodec = baseDecision.StreamVideoCodec ?? "h264",
            SourceVideoCodec = baseDecision.SourceVideoCodec
        };
    }
}
