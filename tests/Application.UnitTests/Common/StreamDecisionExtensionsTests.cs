using K7.Server.Application.Common;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.UnitTests.Common;

public class StreamDecisionExtensionsTests
{
    [Test]
    public void ApplyQualityDownscale_ShouldMarkVideoTranscode_WhenDownscaling()
    {
        var existing = new StreamDecisionDto
        {
            Mode = PlaybackMode.Transmux,
            Reason = TranscodeReason.AudioCodecNotSupported,
            SourceVideoCodec = "hevc",
            StreamVideoCodec = "hevc",
            SourceResolution = "1920x1080"
        };

        var updated = StreamDecisionExtensions.ApplyQualityDownscale(
            existing,
            Constants.VideoQualities[VideoResolutionIdentifier._720p],
            "h264",
            "1920x1080");

        updated.Mode.Should().Be(PlaybackMode.Transcode);
        updated.Reason.Should().HaveFlag(TranscodeReason.QualityDownscale);
        updated.Reason.Should().NotHaveFlag(TranscodeReason.ResolutionNotSupported);
        updated.StreamVideoCodec.Should().Be("h264");
        updated.StreamResolution.Should().Be("1280x720");
    }

    [Test]
    public void ApplyQualityDownscale_ShouldMarkVideoTranscode_WhenSameHeightAsSource()
    {
        var existing = new StreamDecisionDto
        {
            Mode = PlaybackMode.Transmux,
            Reason = TranscodeReason.None,
            SourceVideoCodec = "h264",
            StreamVideoCodec = "h264",
            SourceResolution = "1920x1080"
        };

        var updated = StreamDecisionExtensions.ApplyQualityDownscale(
            existing,
            Constants.VideoQualities[VideoResolutionIdentifier._1080p],
            "h264",
            "1920x1080");

        updated.Mode.Should().Be(PlaybackMode.Transcode);
        updated.Reason.Should().HaveFlag(TranscodeReason.QualityDownscale);
        updated.StreamVideoCodec.Should().Be("h264");
        updated.StreamResolution.Should().Be("1920x1080");
    }

    [Test]
    public void ReleaseQualityDownscale_ShouldRestoreTheCopy_WhenThePlayerReturnsToOriginal()
    {
        var existing = new StreamDecisionDto
        {
            Mode = PlaybackMode.Transmux,
            Reason = TranscodeReason.AudioCodecNotSupported,
            SourceVideoCodec = "hevc",
            StreamVideoCodec = "hevc",
            SourceAudioCodec = "dts",
            StreamAudioCodec = "aac",
            SourceResolution = "1920x1080"
        };

        var downscaled = StreamDecisionExtensions.ApplyQualityDownscale(
            existing,
            Constants.VideoQualities[VideoResolutionIdentifier._720p],
            "h264",
            "1920x1080") with
        {
            VideoEncoder = "libx264",
            IsHardwareAccelerated = false
        };

        var released = StreamDecisionExtensions.ReleaseQualityDownscale(downscaled);

        released.Mode.Should().Be(PlaybackMode.Transmux);
        released.Reason.Should().Be(TranscodeReason.AudioCodecNotSupported);
        released.StreamVideoCodec.Should().Be("hevc");
        released.StreamResolution.Should().Be("1920x1080");
        released.VideoEncoder.Should().BeNull();
        released.StreamAudioCodec.Should().Be("aac");
    }

    [Test]
    public void ReleaseQualityDownscale_ShouldKeepBurnIn_WhenSubtitlesAreStillBurned()
    {
        var burned = new StreamDecisionDto
        {
            Mode = PlaybackMode.Transcode,
            Reason = TranscodeReason.SubtitlesBurnIn | TranscodeReason.QualityDownscale,
            IsSubtitleBurnIn = true,
            SourceVideoCodec = "hevc",
            StreamVideoCodec = "h264",
            SourceResolution = "1920x1080",
            StreamResolution = "1280x720",
            VideoEncoder = "libx264"
        };

        var released = StreamDecisionExtensions.ReleaseQualityDownscale(burned);

        released.Mode.Should().Be(PlaybackMode.Transcode);
        released.Reason.Should().Be(TranscodeReason.SubtitlesBurnIn);
        released.IsSubtitleBurnIn.Should().BeTrue();
        released.StreamVideoCodec.Should().Be("h264");
        released.VideoEncoder.Should().Be("libx264");
    }

    [Test]
    public void ReleaseQualityDownscale_ShouldReturnTheSameDecision_WhenItWasNotDownscaled()
    {
        var existing = new StreamDecisionDto
        {
            Mode = PlaybackMode.Transmux,
            Reason = TranscodeReason.None,
            SourceVideoCodec = "h264",
            StreamVideoCodec = "h264"
        };

        StreamDecisionExtensions.ReleaseQualityDownscale(existing).Should().BeSameAs(existing);
    }
}
