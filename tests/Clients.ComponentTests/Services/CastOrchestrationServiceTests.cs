using K7.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class CastOrchestrationServiceTests
{
    private static readonly CastDeviceInfo LivingRoom = new("route-1", "Living room");

    private ICastService _cast = null!;
    private IPlayerService _player = null!;
    private IStreamingService _streaming = null!;
    private IK7ServerService _server = null!;
    private IDeviceStorageService _storage = null!;
    private IRemoteControlService _remoteControl = null!;
    private IUserPreferencesService _preferences = null!;
    private CastOrchestrationService _sut = null!;
    private Guid _sessionId;
    private Guid _indexedFileId;
    private Func<int, Task<bool>>? _audioTrackRequested;
    private Func<int?, Task<bool>>? _subtitleTrackRequested;

    [SetUp]
    public void SetUp()
    {
        _cast = Substitute.For<ICastService>();
        _player = Substitute.For<IPlayerService>();
        _streaming = Substitute.For<IStreamingService>();
        _server = Substitute.For<IK7ServerService>();
        _storage = Substitute.For<IDeviceStorageService>();
        _remoteControl = Substitute.For<IRemoteControlService>();
        _preferences = Substitute.For<IUserPreferencesService>();
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>()).Returns(new VideoPlayerSettingsDto());
        _sessionId = Guid.NewGuid();
        _indexedFileId = Guid.NewGuid();

        _cast.ListsDevices.Returns(true);
        _cast.CastAsync(Arg.Any<CastMediaRequest>()).Returns(true);
        _storage.Get(PreferenceKeys.DEVICE_ID, Arg.Any<string?>()).Returns(Guid.NewGuid().ToString());
        _server.GetAbsoluteUri(Arg.Any<string?>()).Returns(call => ToAbsolute(call.Arg<string?>(), "https://k7.lan/"));
        _streaming.GenerateEphemeralTokenAsync(_sessionId, Arg.Any<CancellationToken>()).Returns("tok");
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"));
        _remoteControl.When(r => r.CastAudioTrackRequested += Arg.Any<Func<int, Task<bool>>>())
            .Do(call => _audioTrackRequested = call.Arg<Func<int, Task<bool>>>());
        _remoteControl.When(r => r.CastSubtitleTrackRequested += Arg.Any<Func<int?, Task<bool>>>())
            .Do(call => _subtitleTrackRequested = call.Arg<Func<int?, Task<bool>>>());

        _sut = new CastOrchestrationService(
            _cast,
            _player,
            Substitute.For<IAudioPlayerService>(),
            _streaming,
            _server,
            _storage,
            _remoteControl,
            _preferences);
    }

    [Test]
    public async Task CastMediaAsync_ShouldConnectToChosenReceiver_WhenPlatformListsDevices()
    {
        var cast = await _sut.CastMediaAsync(LivingRoom, Item());

        cast.Should().BeTrue();
        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r =>
            r.DeviceId == "route-1"
            && r.StreamUrl == "https://k7.lan/api/stream/master.m3u8?ephemeral_token=tok"
            && r.StartPosition == 120));
        _remoteControl.Received(1).StartCastSession(
            "Living room", false, "Movie", null, null, null, 3600, 120, Arg.Any<CastSessionTracks?>(), Arg.Any<CastSessionMedia?>());
    }

    [Test]
    public async Task CastMediaAsync_ShouldLetPlatformPick_WhenPlatformShowsItsOwnPicker()
    {
        _cast.ListsDevices.Returns(false);

        await _sut.CastMediaAsync(new CastDeviceInfo("default", "Chromecast"), Item());

        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r => r.DeviceId == null));
    }

    [Test]
    public async Task CastMediaAsync_ShouldRevokeTokenAndSkipRemoteSession_WhenReceiverFails()
    {
        _cast.CastAsync(Arg.Any<CastMediaRequest>()).Returns(false);

        var cast = await _sut.CastMediaAsync(LivingRoom, Item());

        cast.Should().BeFalse();
        await _streaming.Received(1).RevokeEphemeralTokenAsync(_sessionId, Arg.Any<CancellationToken>());
        _remoteControl.DidNotReceiveWithAnyArgs().StartCastSession(default!, default, default, default, default, default, default, default);
    }

    [Test]
    public async Task CastMediaAsync_ShouldNotCast_WhenServerCreatesNoSession()
    {
        _streaming.CreateStreamSessionAsync(Arg.Any<CreateStreamSessionRequest>(), Arg.Any<CancellationToken>())
            .Returns((StreamingSessionDto?)null);

        var cast = await _sut.CastMediaAsync(LivingRoom, Item());

        cast.Should().BeFalse();
        await _cast.DidNotReceiveWithAnyArgs().CastAsync(default!);
    }

    [Test]
    public async Task CastCurrentVideoAsync_ShouldKeepLocalPlayback_WhenReceiverFails()
    {
        _player.Source.Returns(new PlayerSource
        {
            StreamSessionId = _sessionId,
            Url = "https://k7.lan/api/stream/master.m3u8",
            Title = "Movie"
        });
        _cast.CastAsync(Arg.Any<CastMediaRequest>()).Returns(false);

        var cast = await _sut.CastCurrentVideoAsync(LivingRoom);

        cast.Should().BeFalse();
        _player.DidNotReceive().Stop();
        _remoteControl.DidNotReceiveWithAnyArgs().StartCastSession(default!, default, default, default, default, default, default, default);
    }

    [Test]
    public async Task CastCurrentVideoAsync_ShouldStopLocalPlaybackAndOpenRemote_WhenReceiverLoads()
    {
        _player.Source.Returns(new PlayerSource
        {
            StreamSessionId = _sessionId,
            Url = "https://k7.lan/api/stream/master.m3u8",
            Title = "Movie"
        });

        var cast = await _sut.CastCurrentVideoAsync(LivingRoom);

        cast.Should().BeTrue();
        _player.Received(1).Stop();
        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r => r.DeviceId == "route-1"));
        _remoteControl.ReceivedWithAnyArgs(1).StartCastSession(default!, default, default, default, default, default, default, default);
    }

    [Test]
    public async Task CastCurrentVideoAsync_ShouldCastNewServerSession_WhenSourceHasIndexedFile()
    {
        _player.Source.Returns(new PlayerSource
        {
            StreamSessionId = Guid.NewGuid(),
            IndexedFileId = _indexedFileId,
            Url = "/api/player/manifest.m3u8?startSeconds=120.000",
            Title = "Movie"
        });
        _player.CurrentTime.Returns(120);

        var cast = await _sut.CastCurrentVideoAsync(LivingRoom);

        cast.Should().BeTrue();
        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r =>
            r.StreamUrl == "https://k7.lan/api/stream/master.m3u8?ephemeral_token=tok"
            && r.StartPosition == 120));
        _player.Received(1).Stop();
    }

    [Test]
    public async Task CastCurrentVideoAsync_ShouldSendAbsoluteUrl_WhenPlayerUrlIsRelative()
    {
        _player.Source.Returns(new PlayerSource
        {
            StreamSessionId = _sessionId,
            Url = "/api/stream/master.m3u8",
            Title = "Movie"
        });

        await _sut.CastCurrentVideoAsync(LivingRoom);

        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r =>
            r.StreamUrl == "https://k7.lan/api/stream/master.m3u8?ephemeral_token=tok"));
    }

    [Test]
    public async Task CastMediaAsync_ShouldNotCast_WhenServerIsOpenedAsLocalhost()
    {
        _server.GetAbsoluteUri(Arg.Any<string?>()).Returns(call => ToAbsolute(call.Arg<string?>(), "http://localhost:5000/"));

        var cast = await _sut.CastMediaAsync(LivingRoom, Item());

        cast.Should().BeFalse();
        await _streaming.DidNotReceiveWithAnyArgs().CreateStreamSessionAsync(default!);
        await _cast.DidNotReceiveWithAnyArgs().CastAsync(default!);
    }

    [Test]
    public async Task CastMediaAsync_ShouldOfferTextSubtitlesOnly_WhenFileHasTextAndImageSubtitles()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true);

        await _sut.CastMediaAsync(LivingRoom, Item());

        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r =>
            r.TextTracks.Count == 1
            && r.TextTracks[0].Id == 3
            && r.TextTracks[0].Url == $"https://k7.lan/api/indexed-files/{_indexedFileId}/subtitles/2.vtt?ephemeral_token=tok"));
        _remoteControl.Received(1).StartCastSession(
            "Living room", false, "Movie", null, null, null, 3600, 120,
            Arg.Is<CastSessionTracks?>(t => t!.AudioTracks.Count == 2 && t.SubtitleTracks.Count == 1),
            Arg.Is<CastSessionMedia?>(m => m!.IndexedFileId == _indexedFileId));
    }

    [Test]
    public async Task CastAudioTrackRequested_ShouldReloadWithTrackAtCurrentPosition_WhenCasting()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true);
        await _sut.CastMediaAsync(LivingRoom, Item());
        _remoteControl.Position.Returns(300);

        var changed = await _audioTrackRequested!(1);

        changed.Should().BeTrue();
        await _streaming.Received(1).CreateStreamSessionAsync(
            Arg.Is<CreateStreamSessionRequest>(r => r.AudioTrackIndex == 1), Arg.Any<CancellationToken>());
        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r => r.StartPosition == 300 && r.DeviceId == "route-1"));
    }

    [Test]
    public async Task CastSubtitleTrackRequested_ShouldShowTrack_WhenVttIsReady()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true);
        _streaming.GetSubtitleVttAvailabilityAsync(_indexedFileId, 2, Arg.Any<CancellationToken>())
            .Returns(SubtitleVttAvailability.Ready);
        _cast.SetActiveTextTrackAsync(Arg.Any<int?>()).Returns(true);
        await _sut.CastMediaAsync(LivingRoom, Item());

        var shown = await _subtitleTrackRequested!(2);

        shown.Should().BeTrue();
        await _cast.Received(1).SetActiveTextTrackAsync(3);
    }

    [Test]
    public async Task CastSubtitleTrackRequested_ShouldRefuse_WhenTrackIsAnImage()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true);
        await _sut.CastMediaAsync(LivingRoom, Item());

        var shown = await _subtitleTrackRequested!(3);

        shown.Should().BeFalse();
        await _cast.DidNotReceiveWithAnyArgs().SetActiveTextTrackAsync(default);
    }

    [Test]
    public async Task CastSubtitleTrackRequested_ShouldHideSubtitles_WhenNoneIsPicked()
    {
        _cast.SetActiveTextTrackAsync(null).Returns(true);

        var hidden = await _subtitleTrackRequested!(null);

        hidden.Should().BeTrue();
        await _cast.Received(1).SetActiveTextTrackAsync(null);
    }

    [Test]
    public async Task MediaStatusUpdated_ShouldSaveProgress_WhenCastMovieIsPlaying()
    {
        var mediaId = Guid.NewGuid();
        await _sut.CastMediaAsync(LivingRoom, Item() with { MediaId = mediaId });

        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("playing", 130, 3600, 1));

        await _streaming.Received(1).ReportPlaybackProgressAsync(
            mediaId, _sessionId, Arg.Any<Guid>(), 130, 3600, (int)K7.Server.Domain.Enums.PlaybackState.Playing,
            Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<int?>(), Arg.Any<int?>(), _indexedFileId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task StateChanged_ShouldSaveLastPosition_WhenCastEndsOutsideTheApp()
    {
        var mediaId = Guid.NewGuid();
        await _sut.CastMediaAsync(LivingRoom, Item() with { MediaId = mediaId });
        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("buffering", 0, 3600, 1));
        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("paused", 900, 3600, 1));
        _cast.IsCasting.Returns(false);

        _cast.StateChanged += Raise.Event<Action>();

        await _streaming.Received(1).ReportPlaybackProgressAsync(
            mediaId, _sessionId, Arg.Any<Guid>(), 900, 3600, (int)K7.Server.Domain.Enums.PlaybackState.Idle,
            Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<int?>(), Arg.Any<int?>(), _indexedFileId, Arg.Any<CancellationToken>());
    }

    private static Uri? ToAbsolute(string? url, string baseUrl) =>
        url is null ? null : new Uri(new Uri(baseUrl), url);

    private CastMediaItem Item() => new()
    {
        IndexedFileId = _indexedFileId,
        Title = "Movie",
        Duration = 3600,
        StartPosition = 120
    };

    [Test]
    public async Task CastMediaAsync_ShouldSendUserSubtitleStyle_WhenFileHasTextSubtitles()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true);
        _preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>()).Returns(new VideoPlayerSettingsDto
        {
            SubtitleFontColor = "#FFFF00",
            SubtitleBackgroundOpacity = 0,
            SubtitleFontSize = SubtitleFontSize.Large
        });

        await _sut.CastMediaAsync(LivingRoom, Item());

        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r =>
            r.TextStyle != null
            && r.TextStyle.ForegroundColor == "#FFFF00FF"
            && r.TextStyle.BackgroundColor == "#00000000"
            && r.TextStyle.FontScale > 1));
    }

    [Test]
    public async Task CastMediaAsync_ShouldUseServerTracks_WhenCallerPickedNone()
    {
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"), withTracks: true, audioIndex: 1, subtitleIndex: 2);

        await _sut.CastMediaAsync(LivingRoom, Item());

        _remoteControl.Received(1).StartCastSession(
            "Living room", false, "Movie", null, null, null, 3600, 120,
            Arg.Is<CastSessionTracks?>(t => t!.SelectedAudioTrackIndex == 1 && t.SelectedSubtitleTrackIndex == 2),
            Arg.Any<CastSessionMedia?>());
    }

    private void ReturnSession(Uri uri, bool withTracks = false, int? audioIndex = null, int? subtitleIndex = null) =>
        _streaming.CreateStreamSessionAsync(
                Arg.Is<CreateStreamSessionRequest>(r => r.IndexedFileId == _indexedFileId),
                Arg.Any<CancellationToken>())
            .Returns(new StreamingSessionDto
            {
                Id = _sessionId,
                IndexedFileId = _indexedFileId,
                PlaybackSettings = new PlaybackSettingsDto { AudioTrackIndex = audioIndex ?? 0, SubtitleTrackIndex = subtitleIndex },
                Source = new IndexedFileStreamUri { Uri = uri, MimeType = "application/x-mpegURL" },
                AudioTracks = withTracks
                    ? [new AudioFileTrackDto { Index = 0, Channels = 6, Language = "fre" }, new AudioFileTrackDto { Index = 1, Channels = 2, Language = "eng" }]
                    : [],
                SubtitleTracks = withTracks
                    ? [new SubtitleFileTrackDto { Index = 2, Language = "fre", IsTextBased = true }, new SubtitleFileTrackDto { Index = 3, Language = "eng", Codec = "hdmv_pgs_subtitle" }]
                    : []
            });
}
