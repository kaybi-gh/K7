using K7.Server.Application.Helpers;
using K7.Shared;

namespace K7.Server.Application.UnitTests.Helpers;

public class HlsPlaybackHintsTests
{
    [Test]
    public void ForSegment_ShouldReportServer_WhenTheEncodeWaitIsLong()
    {
        var hints = HlsPlaybackHints.ForSegment(waitMs: 1800, activeVideoEncodes: 1);

        hints[HlsPlaybackHintHeaders.Congestion].Should().Be(HlsPlaybackHintHeaders.CongestionServer);
        hints[HlsPlaybackHintHeaders.SegmentWaitMs].Should().Be("1800");
        hints[HlsPlaybackHintHeaders.TranscodeActive].Should().Be("1");
    }

    [Test]
    public void ForSegment_ShouldReportNone_WhenTheSegmentWasAlreadyReady()
    {
        var hints = HlsPlaybackHints.ForSegment(waitMs: 40, activeVideoEncodes: 2);

        hints[HlsPlaybackHintHeaders.Congestion].Should().Be(HlsPlaybackHintHeaders.CongestionNone);
        hints[HlsPlaybackHintHeaders.TranscodeActive].Should().Be("2");
    }
}
