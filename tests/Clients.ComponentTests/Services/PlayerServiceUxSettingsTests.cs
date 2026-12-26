using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Web.Services;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Enums;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class PlayerServiceUxSettingsTests
{
    private IStreamUriService _streamUri = null!;
    private IDeviceStorageService _storage = null!;
    private IUserPreferencesService _preferences = null!;
    private IConnectivityService _connectivity = null!;
    private IFeatureAccessService _featureAccess = null!;
    private PlayerService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _streamUri = Substitute.For<IStreamUriService>();
        _storage = Substitute.For<IDeviceStorageService>();
        _preferences = Substitute.For<IUserPreferencesService>();
        _connectivity = Substitute.For<IConnectivityService>();
        _featureAccess = Substitute.For<IFeatureAccessService>();
        _storage.Get(Arg.Any<PreferenceKey<int>>(), Arg.Any<int>())
            .Returns(ci => ci.ArgAt<int>(1));
        _storage.Get(Arg.Any<PreferenceKey<double>>(), Arg.Any<double>())
            .Returns(ci => ci.ArgAt<double>(1));
        _storage.Get(Arg.Any<PreferenceKey<bool>>(), Arg.Any<bool>())
            .Returns(ci => ci.ArgAt<bool>(1));
        _storage.Get(Arg.Any<PreferenceKey<string?>>(), Arg.Any<string?>())
            .Returns(ci => ci.ArgAt<string?>(1));

        _sut = new PlayerService(
            _streamUri,
            _storage,
            _preferences,
            _connectivity,
            _featureAccess);
    }

    [Test]
    public void ApplyVideoPlayerUxSettings_ShouldUpdateSkipSecondsAndCache()
    {
        var settings = new VideoPlayerSettingsDto
        {
            SkipBackSeconds = 15,
            SkipForwardSeconds = 45,
            SubtitleFontSize = SubtitleFontSize.Large
        };

        _sut.ApplyVideoPlayerUxSettings(settings);

        _sut.SkipBackSeconds.Should().Be(15);
        _sut.SkipForwardSeconds.Should().Be(45);
        _sut.VideoPlayerUxSettings.Should().BeSameAs(settings);
        _storage.Received(1).Set(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS, 15);
        _storage.Received(1).Set(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS, 45);
    }

    [Test]
    public void SetScreenSleepAllowed_ShouldRaiseEventOnce_WhenValueChanges()
    {
        var raised = 0;
        _sut.ScreenSleepAllowedChanged += () => raised++;

        _sut.SetScreenSleepAllowed(true);
        _sut.SetScreenSleepAllowed(true);

        _sut.ScreenSleepAllowed.Should().BeTrue();
        raised.Should().Be(1);
    }

    [Test]
    public async Task HideAsync_ShouldClearScreenSleepAllowed_WhenOfferWasWaiting()
    {
        _sut.SetScreenSleepAllowed(true);

        await _sut.HideAsync();

        _sut.ScreenSleepAllowed.Should().BeFalse();
    }

    [Test]
    public void ApplyVideoPlayerUxSettings_ShouldClampSkipSecondsToAtLeastOne()
    {
        var settings = new VideoPlayerSettingsDto
        {
            SkipBackSeconds = 0,
            SkipForwardSeconds = -3
        };

        _sut.ApplyVideoPlayerUxSettings(settings);

        _sut.SkipBackSeconds.Should().Be(1);
        _sut.SkipForwardSeconds.Should().Be(1);
    }

    [Test]
    public void ApplyVideoPlayerUxSettings_ShouldRaisePlayerUxSettingsChangedOnce()
    {
        var callCount = 0;
        _sut.PlayerUxSettingsChanged += () => callCount++;

        _sut.ApplyVideoPlayerUxSettings(new VideoPlayerSettingsDto { SkipBackSeconds = 5, SkipForwardSeconds = 20 });

        callCount.Should().Be(1);
    }

    [Test]
    public void ApplyVideoPlayerUxSettings_ShouldPropagateException_WhenSubscriberThrows()
    {
        _sut.PlayerUxSettingsChanged += () => throw new InvalidOperationException("subscriber fault");

        var act = () => _sut.ApplyVideoPlayerUxSettings(new VideoPlayerSettingsDto());

        act.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void ApplyVideoPlayerUxSettings_ShouldNotTouchPlaybackTransportState()
    {
        var mediaId = Guid.NewGuid();
        _sut.Source = new PlayerSource { Url = "https://example/video.m3u8", MediaId = mediaId };
        _sut.PlaybackState = PlaybackState.Playing;
        _sut.CurrentTime = 300;
        _sut.Duration = 5400;
        _sut.Volume = 0.75;
        _sut.PlaybackRate = 1.5;
        _sut.IsMuted = false;

        _sut.ApplyVideoPlayerUxSettings(new VideoPlayerSettingsDto
        {
            SkipBackSeconds = 20,
            SkipForwardSeconds = 40,
            SubtitleFontSize = SubtitleFontSize.Large
        });

        _sut.PlaybackState.Should().Be(PlaybackState.Playing);
        _sut.CurrentTime.Should().Be(300);
        _sut.Duration.Should().Be(5400);
        _sut.Volume.Should().Be(0.75);
        _sut.PlaybackRate.Should().Be(1.5);
        _sut.IsMuted.Should().BeFalse();
        _sut.Source.MediaId.Should().Be(mediaId);
        _sut.Source.Url.Should().Be("https://example/video.m3u8");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldStartOnTheSavedRung_WhenTranscodeIsAllowed()
    {
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto { NetworkQuality = PlaybackQualityPreference.P720 });
        _featureAccess.HasCapabilityAsync(Capability.CanTranscode).Returns(false);
        _sut.SetTranscodeAllowed(true);

        await StartPlaybackAsync();

        _sut.SelectedQuality!.Label.Should().Be("720p");
        _sut.SelectedQuality.IsOriginal.Should().BeFalse();
        _sut.Source!.Url.Should().Contain("Quality=720p");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldStayOnOriginal_WhenTranscodeIsDenied()
    {
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto { NetworkQuality = PlaybackQualityPreference.P720 });
        _featureAccess.HasCapabilityAsync(Capability.CanTranscode).Returns(false);

        await StartPlaybackAsync();

        _sut.SelectedQuality!.IsOriginal.Should().BeTrue();
        _sut.Source!.Url.Should().NotContain("Quality=");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldUseCellularQuality_WhenTheLinkIsCellular()
    {
        _connectivity.IsCellular.Returns(true);
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto
            {
                NetworkQuality = PlaybackQualityPreference.Original,
                CellularQuality = PlaybackQualityPreference.P480
            });
        _sut.SetTranscodeAllowed(true);

        await StartPlaybackAsync();

        _sut.SelectedQuality!.Label.Should().Be("480p");
        _sut.Source!.Url.Should().Contain("Quality=480p");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldStartInAuto_WithoutAQualityQuery()
    {
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto { NetworkQuality = PlaybackQualityPreference.Auto });
        _sut.SetTranscodeAllowed(true);

        await StartPlaybackAsync();

        _sut.SelectedQuality!.IsAuto.Should().BeTrue();
        _sut.Source!.Url.Should().NotContain("Quality=");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldOfferOnlyOriginal_WhenServerDoesNotTranscode()
    {
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto { NetworkQuality = PlaybackQualityPreference.P720 });
        _sut.SetTranscodeAllowed(true);

        await StartPlaybackAsync(videoTranscodingAllowed: false);

        _sut.AvailableQualities.Should().ContainSingle(q => q.IsOriginal);
        _sut.SelectedQuality!.IsOriginal.Should().BeTrue();
        _sut.Source!.Url.Should().NotContain("Quality=");
    }

    [Test]
    public async Task PlayIndexedFileAsync_ShouldCloseWithAMessage_WhenServerRefusesTheEncode()
    {
        _streamUri.GetOrCreateSessionAsync(
                Arg.Any<Guid>(), Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<double?>(), Arg.Any<CancellationToken>())
            .Returns<StreamingSessionDto>(_ => throw new HttpRequestException(
                "refused", inner: null, System.Net.HttpStatusCode.UnsupportedMediaType));
        var failed = false;
        _sut.PlaybackStartFailed += () => failed = true;

        await _sut.PlayIndexedFileAsync(Guid.NewGuid(), Array.Empty<AudioFileTrackDto>());

        failed.Should().BeTrue();
        _sut.IsVisible.Should().BeFalse();
        _sut.PlaybackStartFailureMessageKey.Should().Be("VideoTranscodingDisabled");
    }

    private async Task StartPlaybackAsync(bool videoTranscodingAllowed = true)
    {
        var sessionId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        _streamUri.GetOrCreateSessionAsync(
                fileId,
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>())
            .Returns(new StreamingSessionDto
            {
                Id = sessionId,
                IndexedFileId = fileId,
                PlaybackSettings = new PlaybackSettingsDto(),
                Source = new IndexedFileStreamUri
                {
                    Uri = new Uri($"/api/indexed-files/{fileId}/hls-stream/manifest.m3u8?streamSessionId={sessionId}", UriKind.Relative),
                    MimeType = "application/vnd.apple.mpegurl",
                    VideoTranscodingAllowed = videoTranscodingAllowed
                }
            });

        await _sut.PlayIndexedFileAsync(
            fileId,
            Array.Empty<AudioFileTrackDto>(),
            videoResolution: VideoResolutionIdentifier._1080p);
    }
}
