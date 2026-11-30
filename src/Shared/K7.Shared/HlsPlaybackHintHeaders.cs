namespace K7.Shared;

/// <summary>
/// Optional HLS segment response headers. Old clients ignore them.
/// A missing header never blocks playback.
/// </summary>
public static class HlsPlaybackHintHeaders
{
    public const string SegmentWaitMs = "X-K7-Segment-Wait-Ms";

    public const string TranscodeActive = "X-K7-Transcode-Active";

    public const string Congestion = "X-K7-Congestion";

    public const string CongestionServer = "server";

    public const string CongestionNone = "none";
}
