using System.Globalization;
using K7.Shared;

namespace K7.Server.Application.Helpers;

/// <summary>
/// Server-side congestion hints attached to HLS segment responses.
/// "server" means this response waited on ffmpeg. The client decides whether
/// its own link is the limit. Old clients ignore the headers.
/// </summary>
public static class HlsPlaybackHints
{
    public const int ServerWaitCongestedMs = 1500;

    public static IReadOnlyDictionary<string, string> ForSegment(int waitMs, int activeVideoEncodes)
    {
        var waited = Math.Max(0, waitMs);
        var active = Math.Max(0, activeVideoEncodes);
        var congestion = waited >= ServerWaitCongestedMs
            ? HlsPlaybackHintHeaders.CongestionServer
            : HlsPlaybackHintHeaders.CongestionNone;

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HlsPlaybackHintHeaders.SegmentWaitMs] = waited.ToString(CultureInfo.InvariantCulture),
            [HlsPlaybackHintHeaders.TranscodeActive] = active.ToString(CultureInfo.InvariantCulture),
            [HlsPlaybackHintHeaders.Congestion] = congestion
        };
    }
}
