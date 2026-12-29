using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class StreamDetailSidebarTests
{
    [Test]
    public void Render_ShouldSayWhatWasConverted_OnTheLineOfEachTrack()
    {
        var lines = Render(new StreamDetailModel
        {
            HasStreamDetails = true,
            Mode = "Transcode",
            SourceVideoCodec = "hevc",
            StreamVideoCodec = "h264",
            Resolution = "1920x1080",
            VideoDecision = "Transcode",
            VideoEncoder = "h264_nvenc",
            IsHardwareAccelerated = true,
            SourceAudioCodec = "aac",
            StreamAudioCodec = "aac",
            AudioDecision = "Direct",
            AudioTrackLanguage = "fre",
            AudioTrackTitle = "fre",
            AudioChannelLayout = "5.1(side)"
        });

        lines["Video"].Should().Be("Change1920x1080, ModeTranscode, h264_nvenc (Hardware)");
        lines["Audio"].Should().StartWith("AAC").And.EndWith("5.1, ModeDirect").And.NotContain("fre,");
    }

    [Test]
    public void Render_ShouldGiveEveryReasonOfAConversion()
    {
        var lines = Render(new StreamDetailModel
        {
            HasStreamDetails = true,
            Mode = "Transcode",
            Reason = TranscodeReason.AudioCodecNotSupported | TranscodeReason.SubtitlesBurnIn
        });

        lines["Mode"].Should().Be("ModeTranscodeReasonAudioCodec, ReasonSubtitles");
    }

    [Test]
    public void Render_ShouldLeaveOutTheVideo_WhenTheMediaHasNone()
    {
        var lines = Render(new StreamDetailModel { HasStreamDetails = true, Mode = "Direct", VideoDecision = "Direct", SourceAudioCodec = "flac" });

        lines.Should().NotContainKey("Video");
        lines["Audio"].Should().Be("FLAC");
    }

    [Test]
    public void Render_ShouldNotRepeatTheClient_WhenTheDeviceAlreadyNamesIt()
    {
        Render(new StreamDetailModel { DeviceName = "K7 Web", DeviceClient = "Web" })["Device"].Should().Be("K7 Web");
        Render(new StreamDetailModel { DeviceName = "Salon", DeviceClient = "App" })["Device"].Should().Be("SalonApp");
    }

    private static Dictionary<string, string> Render(StreamDetailModel model)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        var cut = ctx.Render<StreamDetailSidebar>(p => p.Add(x => x.Model, model));
        return cut.FindAll(".detail-sidebar__part dl > div").ToDictionary(
            line => line.QuerySelector("dt")!.TextContent,
            line => string.Concat(line.QuerySelector("dd")!.TextContent.Split('\n').Select(text => text.Trim())));
    }
}
