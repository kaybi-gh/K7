using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class ExoAudioSyncTraceTests
{
    [Test]
    public void AudioTrack_ShouldNameBitstreamEncoding_WhenPassthroughOpens()
    {
        ExoAudioSyncTrace
            .AudioTrack(initialized: true, 18, 48000, 0xfc, tunneling: false, offload: false, 36864)
            .Should().Be("AudioTrack init enc=E_AC3_JOC(18) rate=48000 ch=0xfc tunnel=off offload=off buf=36864");
    }

    [Test]
    public void AudioTrack_ShouldSayRelease_WhenTrackCloses()
    {
        ExoAudioSyncTrace
            .AudioTrack(initialized: false, 2, 48000, 12, tunneling: false, offload: false, 1024)
            .Should().StartWith("AudioTrack release enc=PCM_16(2)");
    }

    [Test]
    public void EncodingName_ShouldKeepTheNumber_WhenEncodingIsUnknown()
    {
        ExoAudioSyncTrace.EncodingName(999).Should().Be("ENC(999)");
    }

    [Test]
    public void Discontinuity_ShouldNameTheReason_WhenPlayerJumpsInternally()
    {
        ExoAudioSyncTrace.Discontinuity(5, 1200, 0).Should().Be("Discontinuity reason=internal from=1200 to=0");
    }

    [Test]
    public void DiscontinuityName_ShouldFallBackToTheNumber_WhenReasonIsUnknown()
    {
        ExoAudioSyncTrace.DiscontinuityName(42).Should().Be("42");
    }

    [Test]
    public void Underrun_ShouldCarryBufferAndPosition()
    {
        ExoAudioSyncTrace.Underrun(36864, 250, 310, 4200)
            .Should().Be("AudioUnderrun buf=36864 bufMs=250 sinceFeedMs=310 pos=4200");
    }

    [Test]
    public void PositionAdvancing_ShouldCarryStartLag()
    {
        ExoAudioSyncTrace.PositionAdvancing(80, 640).Should().Be("AudioPosition advancing pos=80 startLagMs=640");
    }

    [Test]
    public void InputFormat_ShouldTolerateMissingValues()
    {
        ExoAudioSyncTrace.InputFormat(null, 6, 48000, null).Should().Be("AudioInput mime= ch=6 rate=48000 lang=");
    }
}
