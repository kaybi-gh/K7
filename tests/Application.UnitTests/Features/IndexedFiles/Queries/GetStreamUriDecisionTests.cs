using K7.Server.Application.Features.IndexedFiles.Queries.GetStreamUri;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Queries;

public class GetStreamUriDecisionTests
{
    [Test]
    public void GetAudioFileStreamUri_ShouldReturnDirect_WhenContainerAndCodecSupported()
    {
        var device = CreateDevice(["audio-mp3-mp3"]);
        var (indexedFile, metadata) = CreateAudioFile("mp3", "mp3");
        var request = new GetStreamUriQuery { Id = indexedFile.Id, StreamSessionId = Guid.NewGuid() };

        var (uri, decision) = GetStreamUriQueryHandler.GetAudioFileStreamUri(device, indexedFile, metadata, request);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        uri.MimeType.Should().Be("audio/mpeg");
        uri.Uri.ToString().Should().Contain(indexedFile.Id.ToString());
    }

    [Test]
    public void GetAudioFileStreamUri_ShouldReturnDirect_WhenWebClient()
    {
        var device = CreateDevice(["audio-mp3-mp3"], ClientType.Web, OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateAudioFile("mp3", "mp3");
        var request = new GetStreamUriQuery { Id = indexedFile.Id, StreamSessionId = Guid.NewGuid() };

        var (_, decision) = GetStreamUriQueryHandler.GetAudioFileStreamUri(device, indexedFile, metadata, request);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [Test]
    public void GetAudioFileStreamUri_ShouldReturnHlsTranscode_WhenCodecUnsupported()
    {
        var device = CreateDevice(["audio-mp4-aac"]);
        var (indexedFile, metadata) = CreateAudioFile("flac", "flac");
        var request = new GetStreamUriQuery { Id = indexedFile.Id, StreamSessionId = Guid.NewGuid() };

        var (uri, decision) = GetStreamUriQueryHandler.GetAudioFileStreamUri(device, indexedFile, metadata, request);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.AudioCodecNotSupported);
        decision.StreamAudioCodec.Should().Be("aac");
        uri.MimeType.Should().Be("application/vnd.apple.mpegurl");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeBothCodecs_WhenDeviceFormatsAreEmpty_AndDirectPlayOnceTheyArrive()
    {
        var (indexedFile, metadata) = CreateVideoFile("mp4", "h264", "aac");
        var video = metadata.VideoTracks.First();
        video.Profile = "High";
        video.Level = 50;
        video.BitDepth = 8;
        video.PixelFormat = "yuv420p";
        var audio = metadata.AudioTracks.First();
        audio.Profile = "LC";
        audio.Channels = 2;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, emptyDecision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            CreateDevice([]), indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        emptyDecision.Mode.Should().Be(PlaybackMode.Transcode);
        emptyDecision.Reason.Should().HaveFlag(TranscodeReason.VideoCodecNotSupported);
        emptyDecision.Reason.Should().HaveFlag(TranscodeReason.AudioCodecNotSupported);

        var (_, readyDecision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]),
            indexedFile,
            metadata,
            request,
            hlsSegmentsAvailable: true,
            subtitleTrackIndex: null);

        readyDecision.Mode.Should().Be(PlaybackMode.Direct);
        readyDecision.Reason.Should().Be(TranscodeReason.None);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenAudioAndVideoSupported()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]);
        var (indexedFile, metadata) = CreateVideoFile("mp4", "h264", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        uri.MimeType.Should().Be("video/mp4");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenMatroskaHevcAacSupported()
    {
        var device = CreateDevice(["audio-matroska-aac", "video-matroska-aac-hevc"]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        uri.MimeType.Should().Be("video/x-matroska");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenFfprobeCodecAliasesMatchCatalog()
    {
        var device = CreateDevice(["audio-matroska-pcm", "video-matroska-mpeg2"]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "mpeg2video", "pcm_s16le");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        uri.MimeType.Should().Be("video/x-matroska");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenM4vHevcAacSupported()
    {
        var device = CreateDevice(["audio-m4v-aac", "video-m4v-hevc"]);
        var (indexedFile, metadata) = CreateVideoFile("m4v", "hevc", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenIosNativeAv1()
    {
        var device = CreateDevice(
            ["audio-matroska-opus", "video-matroska-av1"],
            ClientType.Native,
            OperatingSystem.iOS);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "av01", "opus");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [TestCase(OperatingSystem.Unknown)]
    [TestCase(OperatingSystem.Windows)]
    [TestCase(OperatingSystem.Android)]
    public void GetVideoFileStreamUri_ShouldReturnHlsRemux_WhenWebClientEvenIfCodecsSupported(
        OperatingSystem operatingSystem)
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264"],
            ClientType.Web,
            operatingSystem);
        var (indexedFile, metadata) = CreateVideoFile("mp4", "h264", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.Reason.Should().Be(TranscodeReason.None);
        decision.StreamVideoCodec.Should().Be("h264");
        uri.MimeType.Should().Be("application/vnd.apple.mpegurl");
        uri.Uri.ToString().Should().NotContain("TranscodingVideoCodec=");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldDirectPlay_WhenWindowsNativeLibVlc()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264"],
            ClientType.Native,
            OperatingSystem.Windows);
        var (indexedFile, metadata) = CreateVideoFile("mp4", "h264", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldDirectPlay_WhenWindowsNativeEac3InMatroska()
    {
        var device = CreateDevice(
            ["audio-matroska-eac3", "video-matroska-eac3-h264", "audio-mp4-eac3", "audio-mp4-aac"],
            ClientType.Native,
            OperatingSystem.Windows);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "eac3");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        decision.StreamAudioCodec.Should().Be("eac3");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeNeverRemux_WhenWindowsHlsWithEac3()
    {
        // Container mismatch => HLS on Windows; always transcode for Video.js, never remux copy.
        var device = CreateDevice(
            ["audio-mp4-eac3", "audio-mp4-aac", "video-mp4-eac3-h264", "video-mp4-aac-h264"],
            ClientType.Native,
            OperatingSystem.Windows);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "eac3");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.SourceAudioCodec.Should().Be("eac3");
        decision.StreamAudioCodec.Should().Be("aac");
        decision.StreamVideoCodec.Should().Be("h264");
        uri.MimeType.Should().Be("application/vnd.apple.mpegurl");
        uri.Uri.ToString().Should().Contain("AudioTrackTranscodings=");
        uri.Uri.ToString().Should().Contain("aac");
        uri.Uri.ToString().Should().Contain("TranscodingVideoCodec=h264");
        uri.Uri.ToString().Should().Contain("VideoCodecsOnly=true");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldDirectPlay_WhenNativeResolutionExceedsDisplayHeight()
    {
        var device = CreateDevice(
            ["audio-matroska-aac", "video-matroska-aac-hevc"],
            ClientType.Native,
            OperatingSystem.Windows);
        device.DisplayScreenHeight = 720;
        device.DisplayResolutionHeight = 1080;
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Width = 3840;
        videoTrack.Height = 2160;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
        decision.StreamVideoCodec.Should().Be("hevc");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemux_WhenWebResolutionExceedsDisplayHeight()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264"],
            ClientType.Web,
            OperatingSystem.Unknown);
        device.DisplayScreenHeight = 720;
        device.DisplayResolutionHeight = 1080;
        var (indexedFile, metadata) = CreateVideoFile("mp4", "h264", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.Reason.Should().Be(TranscodeReason.None);
        decision.StreamVideoCodec.Should().Be("h264");
        uri.Uri.ToString().Should().NotContain("TranscodingVideoCodec=");
        uri.Uri.ToString().Should().NotContain("Quality=");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemux4K_WhenWebDisplayIs1080pAndCodecSupported()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        device.DisplayScreenHeight = 1080;
        device.DisplayResolutionHeight = 1080;
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Width = 3840;
        videoTrack.Height = 2160;
        videoTrack.Profile = "Main";
        videoTrack.BitDepth = 8;
        metadata.VideoResolution = VideoResolutionIdentifier._2160p;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.Reason.Should().Be(TranscodeReason.None);
        decision.StreamVideoCodec.Should().Be("hevc");
        uri.Uri.ToString().Should().NotContain("TranscodingVideoCodec=");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldCapEncodeToDisplay_WhenWebMustTranscode4K()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        device.DisplayScreenHeight = 720;
        device.DisplayResolutionHeight = 1080;
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main10Track = metadata.VideoTracks.First();
        main10Track.Width = 3840;
        main10Track.Height = 2160;
        main10Track.Profile = "Main 10";
        main10Track.BitDepth = 10;
        metadata.VideoResolution = VideoResolutionIdentifier._2160p;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.VideoCodecNotSupported);
        decision.Reason.Should().HaveFlag(TranscodeReason.QualityDownscale);
        decision.Reason.Should().NotHaveFlag(TranscodeReason.ResolutionNotSupported);
        decision.StreamVideoCodec.Should().Be("h264");
        decision.StreamResolution.Should().Be("1920x1080");
        uri.Uri.ToString().Should().Contain("Quality=1080p");
        uri.Uri.ToString().Should().Contain("TranscodingVideoCodec=h264");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldCapEncodeToResolution_WhenWindowsHlsMustTranscode4K()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264"],
            ClientType.Native,
            OperatingSystem.Windows);
        device.DisplayScreenHeight = 720;
        device.DisplayResolutionHeight = 1080;
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Width = 3840;
        videoTrack.Height = 2160;
        metadata.VideoResolution = VideoResolutionIdentifier._2160p;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.QualityDownscale);
        decision.StreamResolution.Should().Be("1920x1080");
        uri.Uri.ToString().Should().Contain("Quality=1080p");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldNotCapEncode_WhenResolutionHeightIsMissing()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        device.DisplayScreenHeight = 720;
        device.DisplayResolutionHeight = 0;
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main10Track = metadata.VideoTracks.First();
        main10Track.Width = 3840;
        main10Track.Height = 2160;
        main10Track.Profile = "Main 10";
        main10Track.BitDepth = 10;
        metadata.VideoResolution = VideoResolutionIdentifier._2160p;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.VideoCodecNotSupported);
        decision.Reason.Should().NotHaveFlag(TranscodeReason.QualityDownscale);
        decision.StreamResolution.Should().BeNull();
        uri.Uri.ToString().Should().NotContain("Quality=");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemuxHevcMain10_WhenWebClientReportsMain10()
    {
        var device = CreateDevice(
            [
                "audio-mp4-aac",
                "video-mp4-aac-h264",
                "video-mp4-aac-hevc",
                VideoDecoderProfileTokens.HevcMain10
            ],
            ClientType.Web,
            OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main10Track = metadata.VideoTracks.First();
        main10Track.Profile = "Main 10";
        main10Track.BitDepth = 10;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.StreamVideoCodec.Should().Be("hevc");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeHevcMain10_WhenWebClient()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main10Track = metadata.VideoTracks.First();
        main10Track.Profile = "Main 10";
        main10Track.BitDepth = 10;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.StreamVideoCodec.Should().Be("h264");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemuxHevc8Bit_WhenWebClient()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Profile = "Main";
        videoTrack.BitDepth = 8;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.StreamVideoCodec.Should().Be("hevc");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemuxEac3_WhenWebClientProbedMp4Eac3()
    {
        var device = CreateDevice(
            [
                "audio-mp4-aac",
                "audio-mp4-eac3",
                "video-mp4-aac-h264",
                "video-mp4-aac-hevc"
            ],
            ClientType.Web,
            OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "eac3");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Profile = "Main";
        videoTrack.BitDepth = 8;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.StreamVideoCodec.Should().Be("hevc");
        decision.StreamAudioCodec.Should().Be("eac3");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeEac3_WhenWebClientLacksMp4Eac3()
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", "video-mp4-aac-hevc"],
            ClientType.Web,
            OperatingSystem.Unknown);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "eac3");
        var videoTrack = metadata.VideoTracks.First();
        videoTrack.Profile = "Main";
        videoTrack.BitDepth = 8;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.StreamVideoCodec.Should().Be("hevc");
        decision.StreamAudioCodec.Should().Be("aac");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeEac3_WhenAndroidHlsEvenIfMp4Eac3Advertised()
    {
        var device = CreateDevice(
            [
                "audio-mp4-eac3",
                "audio-mp4-aac",
                "video-mp4-eac3-hevc",
                "video-mp4-aac-hevc"
            ],
            ClientType.Native,
            OperatingSystem.Android);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "eac3");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.StreamAudioCodec.Should().Be("aac");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldReturnDirect_WhenNativeHevcMain10()
    {
        var device = CreateDevice(["audio-matroska-aac", "video-matroska-aac-hevc"]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var nativeHevcTrack = metadata.VideoTracks.First();
        nativeHevcTrack.Profile = "Main 10";
        nativeHevcTrack.BitDepth = 10;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [TestCase(ClientType.Native, OperatingSystem.Android, true)]
    [TestCase(ClientType.Native, OperatingSystem.iOS, true)]
    [TestCase(ClientType.Native, OperatingSystem.MacCatalyst, true)]
    [TestCase(ClientType.Native, OperatingSystem.Windows, true)]
    [TestCase(ClientType.Native, OperatingSystem.Linux, true)]
    [TestCase(ClientType.Web, OperatingSystem.Unknown, false)]
    [TestCase(ClientType.Web, OperatingSystem.Windows, false)]
    public void AllowsVideoDirectPlay_ShouldAllowNativeClients(
        ClientType clientType,
        OperatingSystem operatingSystem,
        bool expected)
    {
        var device = CreateDevice(["video-mp4-aac-h264"], clientType, operatingSystem);
        GetStreamUriQueryHandler.AllowsVideoDirectPlay(device).Should().Be(expected);
    }

    [TestCase(ClientType.Web, OperatingSystem.Unknown, true)]
    [TestCase(ClientType.Native, OperatingSystem.Windows, true)]
    [TestCase(ClientType.Native, OperatingSystem.Linux, true)]
    [TestCase(ClientType.Native, OperatingSystem.Android, false)]
    [TestCase(ClientType.Native, OperatingSystem.iOS, false)]
    public void UsesVideoJsHlsManifest_ShouldApplyToWebAndDesktopWebViewHosts(
        ClientType clientType,
        OperatingSystem operatingSystem,
        bool expected)
    {
        var device = CreateDevice(["video-mp4-aac-h264"], clientType, operatingSystem);
        GetStreamUriQueryHandler.UsesVideoJsHlsManifest(device).Should().Be(expected);
    }

    [TestCase(ClientType.Native, OperatingSystem.Windows, true)]
    [TestCase(ClientType.Native, OperatingSystem.Android, false)]
    [TestCase(ClientType.Native, OperatingSystem.Linux, false)]
    [TestCase(ClientType.Web, OperatingSystem.Windows, false)]
    [TestCase(ClientType.Web, OperatingSystem.Unknown, false)]
    public void ForcesWindowsHlsEncode_ShouldOnlyApplyToNativeWindows(
        ClientType clientType,
        OperatingSystem operatingSystem,
        bool expected)
    {
        var device = CreateDevice(["video-mp4-aac-h264"], clientType, operatingSystem);
        GetStreamUriQueryHandler.ForcesWindowsHlsEncode(device).Should().Be(expected);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldForceTranscode_WhenHlsSegmentsMissing()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]);
        // Container mismatch => not direct, but h264 is supported so segments missing should force transcoding
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "aac");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: false, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.HlsSegmentsUnavailable);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldForceBurnIn_WhenImageSubtitleSelectedOnHlsPath()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]);
        // Non-direct container forces HLS before burn-in is applied.
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "aac");
        metadata.SubtitleTracks.Add(new SubtitleFileTrack
        {
            Index = 1,
            Codec = "hdmv_pgs_subtitle",
            IsTextBased = false
        });
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: 1);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.IsSubtitleBurnIn.Should().BeTrue();
        decision.Reason.Should().HaveFlag(TranscodeReason.SubtitlesBurnIn);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldKeepVideoCopy_WhenDeviceRendersPgsItself()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]);
        device.PlaybackCapabilities.SupportedSubtitlesCodecs = ["webvtt", BitmapSubtitleCodecs.Pgs];
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "aac");
        metadata.SubtitleTracks.Add(new SubtitleFileTrack
        {
            Index = 1,
            Codec = "hdmv_pgs_subtitle",
            IsTextBased = false
        });
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: 1);

        decision.Mode.Should().Be(PlaybackMode.Transmux);
        decision.IsSubtitleBurnIn.Should().BeFalse();
        decision.Reason.Should().NotHaveFlag(TranscodeReason.SubtitlesBurnIn);
        decision.SelectedSubtitleTrackIndex.Should().Be(1);
        uri.Uri.ToString().Should().NotContain("SubtitleBurnInStreamIndex");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldStillBurnIn_WhenBitmapSubtitleIsNotPgs()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"]);
        device.PlaybackCapabilities.SupportedSubtitlesCodecs = ["webvtt", BitmapSubtitleCodecs.Pgs];
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "aac");
        metadata.SubtitleTracks.Add(new SubtitleFileTrack
        {
            Index = 1,
            Codec = "dvd_subtitle",
            IsTextBased = false
        });
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: 1);

        decision.IsSubtitleBurnIn.Should().BeTrue();
    }

    [Test]
    public void GetDeviceBestSupportedAudioMediaFormat_ShouldPreferAacOverOpus()
    {
        var device = CreateDevice(["audio-webm-opus", "audio-mp4-aac"]);
        var formats = device.PlaybackCapabilities.SupportedMediaFormats.ToList();

        var best = GetStreamUriQueryHandler.GetDeviceBestSupportedAudioMediaFormat(formats);

        best.Codec.Should().Be("aac");
    }

    [Test]
    public void GetDeviceBestSupportedVideoMediaFormat_ShouldFallbackToH264_WhenDeviceHasNoVideoFormats()
    {
        var best = GetStreamUriQueryHandler.GetDeviceBestSupportedVideoMediaFormat([]);

        best.VideoCodec.Should().Be("h264");
        best.Container.Should().Be("mp4");
    }

    [Test]
    public void GetDeviceBestSupportedAudioMediaFormat_ShouldFallbackToAac_WhenDeviceHasNoAudioFormats()
    {
        var best = GetStreamUriQueryHandler.GetDeviceBestSupportedAudioMediaFormat([]);

        best.Codec.Should().Be("aac");
        best.Container.Should().Be("mp4");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemux_WhenHevcMain10AndDeviceOnlyAdvertisesMain()
    {
        var device = CreateDevice(
            [
                "audio-matroska-aac",
                "video-matroska-aac-hevc",
                VideoDecoderProfileTokens.HevcMain
            ]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main10 = metadata.VideoTracks.First();
        main10.Profile = "Main 10";
        main10.BitDepth = 10;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().NotBe(PlaybackMode.Direct);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldTranscodeVideo_WhenH264High10AndDeviceLacksHigh10Token()
    {
        // Android phone: video/avc advertised, hardware decoder stops at 8-bit High.
        var device = CreateDevice(
            [
                "audio-matroska-aac",
                "audio-mp4-aac",
                "video-matroska-aac-h264",
                "video-mp4-aac-h264",
                VideoDecoderProfileTokens.HevcMain,
                VideoDecoderProfileTokens.HevcMain10
            ]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "eac3");
        var high10 = metadata.VideoTracks.First();
        high10.Profile = "High 10";
        high10.BitDepth = 10;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.VideoCodecNotSupported);
        decision.StreamVideoCodec.Should().Be("h264");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldDecideOnDefaultVideoTrack_WhenSecondVideoTrackIsLoadedFirst()
    {
        var device = CreateDevice(
            [
                "audio-matroska-aac",
                "audio-mp4-aac",
                "video-matroska-aac-h264",
                "video-mp4-aac-h264",
                VideoDecoderProfileTokens.HevcMain
            ]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "aac");
        var main = metadata.VideoTracks.First();
        main.Index = 0;
        main.IsDefault = true;
        main.Profile = "High 10";
        main.BitDepth = 10;
        var extra = new VideoFileTrack
        {
            Index = 4,
            IsDefault = false,
            Codec = "h264",
            Width = 1920,
            Height = 1080,
            Profile = "",
            Level = -99
        };
        metadata.VideoTracks = [extra, main];
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Transcode);
        decision.Reason.Should().HaveFlag(TranscodeReason.VideoCodecNotSupported);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldRemux_WhenAudioPassthroughOffAndEac3()
    {
        var device = CreateDevice(
            [
                "audio-matroska-eac3",
                "video-matroska-eac3-hevc"
            ]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "eac3");
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0,
            AllowAudioPassthrough = false
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().NotBe(PlaybackMode.Direct);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldDirectPlayHevcMain_WhenProfileAwareAndMainAdvertised()
    {
        var device = CreateDevice(
            [
                "audio-matroska-aac",
                "video-matroska-aac-hevc",
                VideoDecoderProfileTokens.HevcMain
            ]);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "hevc", "aac");
        var main8 = metadata.VideoTracks.First();
        main8.Profile = "Main";
        main8.BitDepth = 8;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (_, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.Mode.Should().Be(PlaybackMode.Direct);
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldCapAacChannelsToDeviceOutput_WhenWebBrowserIsStereo()
    {
        // Firefox: no AC3, stereo output -> AC3 5.1 encodes to 2ch AAC and the master
        // must carry the cap so CHANNELS advertises what is delivered.
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264", AudioOutputChannelTokens.MaxChannels(2)],
            ClientType.Web,
            OperatingSystem.Windows);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "ac3");
        metadata.AudioTracks.First().Channels = 6;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.StreamAudioCodec.Should().Be("aac");
        decision.StreamAudioChannels.Should().Be(2);
        uri.Uri.ToString().Should().Contain("MaxAudioChannels=2");
    }

    [TestCase(OperatingSystem.Windows)]
    [TestCase(OperatingSystem.Linux)]
    public void GetVideoFileStreamUri_ShouldCapAacToStereo_WhenNativeVideoJsHasNoOutputToken(
        OperatingSystem operatingSystem)
    {
        var device = CreateDevice(
            ["audio-mp4-aac", "video-mp4-aac-h264"],
            ClientType.Native,
            operatingSystem);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "ac3");
        metadata.AudioTracks.First().Channels = 6;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.StreamAudioCodec.Should().Be("aac");
        decision.StreamAudioChannels.Should().Be(2);
        uri.Uri.ToString().Should().Contain("MaxAudioChannels=2");
    }

    [Test]
    public void GetVideoFileStreamUri_ShouldKeepSourceAacChannels_WhenDeviceHasNoOutputToken()
    {
        var device = CreateDevice(["audio-mp4-aac", "video-mp4-aac-h264"], ClientType.Web, OperatingSystem.Windows);
        var (indexedFile, metadata) = CreateVideoFile("matroska", "h264", "ac3");
        metadata.AudioTracks.First().Channels = 6;
        var request = new GetStreamUriQuery
        {
            Id = indexedFile.Id,
            StreamSessionId = Guid.NewGuid(),
            AudioTrackIndex = 0
        };

        var (uri, decision) = GetStreamUriQueryHandler.GetVideoFileStreamUri(
            device, indexedFile, metadata, request, hlsSegmentsAvailable: true, subtitleTrackIndex: null);

        decision.StreamAudioChannels.Should().Be(6);
        uri.Uri.ToString().Should().NotContain("MaxAudioChannels");
    }

    private static Device CreateDevice(
        IEnumerable<string> formatIds,
        ClientType clientType = ClientType.Native,
        OperatingSystem operatingSystem = OperatingSystem.Android) => new()
        {
            ClientType = clientType,
            OperatingSystem = operatingSystem,
            PlaybackCapabilities = new DevicePlaybackCapabilities
            {
                SupportedMediaFormatIds = formatIds.ToList()
            }
        };

    private static (IndexedFile File, AudioFileMetadata Metadata) CreateAudioFile(string container, string codec)
    {
        var id = Guid.NewGuid();
        var metadata = new AudioFileMetadata
        {
            Container = container,
            Duration = TimeSpan.FromMinutes(3),
            AudioTrack = new AudioFileTrack
            {
                Index = 0,
                Codec = codec,
                Channels = 2
            }
        };
        var file = new IndexedFile
        {
            Id = id,
            LibraryId = Guid.NewGuid(),
            Name = "track",
            Extension = $".{container}",
            Path = $"/media/track.{container}",
            Hash = 1,
            Size = 1,
            FileMetadata = metadata
        };
        return (file, metadata);
    }

    private static (IndexedFile File, VideoFileMetadata Metadata) CreateVideoFile(
        string container,
        string videoCodec,
        string audioCodec)
    {
        var id = Guid.NewGuid();
        var metadata = new VideoFileMetadata
        {
            Container = container,
            VideoBitrate = 5_000_000,
            VideoResolution = VideoResolutionIdentifier._1080p,
            Duration = TimeSpan.FromHours(2),
            AudioTracks =
            [
                new AudioFileTrack
                {
                    Index = 0,
                    Codec = audioCodec,
                    Channels = 2,
                    IsDefault = true
                }
            ],
            VideoTracks =
            [
                new VideoFileTrack
                {
                    Index = 0,
                    Codec = videoCodec,
                    Width = 1920,
                    Height = 1080,
                    Profile = "high",
                    Level = 40
                }
            ]
        };
        var file = new IndexedFile
        {
            Id = id,
            LibraryId = Guid.NewGuid(),
            Name = "movie",
            Extension = $".{container}",
            Path = $"/media/movie.{container}",
            Hash = 1,
            Size = 1,
            FileMetadata = metadata
        };
        return (file, metadata);
    }
}
