using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Shared;
using K7.Shared.Dtos;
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
    private CastOrchestrationService _sut = null!;
    private Guid _sessionId;
    private Guid _indexedFileId;

    [SetUp]
    public void SetUp()
    {
        _cast = Substitute.For<ICastService>();
        _player = Substitute.For<IPlayerService>();
        _streaming = Substitute.For<IStreamingService>();
        _server = Substitute.For<IK7ServerService>();
        _storage = Substitute.For<IDeviceStorageService>();
        _remoteControl = Substitute.For<IRemoteControlService>();
        _sessionId = Guid.NewGuid();
        _indexedFileId = Guid.NewGuid();

        _cast.ListsDevices.Returns(true);
        _cast.CastAsync(Arg.Any<CastMediaRequest>()).Returns(true);
        _storage.Get(PreferenceKeys.DEVICE_ID, Arg.Any<string?>()).Returns(Guid.NewGuid().ToString());
        _server.GetAbsoluteUri(Arg.Any<string?>()).Returns(call => ToAbsolute(call.Arg<string?>(), "https://k7.lan/"));
        _streaming.GenerateEphemeralTokenAsync(_sessionId, Arg.Any<CancellationToken>()).Returns("tok");
        ReturnSession(new Uri("https://k7.lan/api/stream/master.m3u8"));

        _sut = new CastOrchestrationService(
            _cast,
            _player,
            Substitute.For<IAudioPlayerService>(),
            _streaming,
            _server,
            _storage,
            _remoteControl);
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
            "Living room", false, "Movie", null, null, null, 3600, 120);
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
        _player.DidNotReceive().Pause();
        _remoteControl.DidNotReceiveWithAnyArgs().StartCastSession(default!, default, default, default, default, default, default, default);
    }

    [Test]
    public async Task CastCurrentVideoAsync_ShouldPauseAndOpenRemote_WhenReceiverLoads()
    {
        _player.Source.Returns(new PlayerSource
        {
            StreamSessionId = _sessionId,
            Url = "https://k7.lan/api/stream/master.m3u8",
            Title = "Movie"
        });

        var cast = await _sut.CastCurrentVideoAsync(LivingRoom);

        cast.Should().BeTrue();
        _player.Received(1).Pause();
        await _cast.Received(1).CastAsync(Arg.Is<CastMediaRequest>(r => r.DeviceId == "route-1"));
        _remoteControl.ReceivedWithAnyArgs(1).StartCastSession(default!, default, default, default, default, default, default, default);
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

    private static Uri? ToAbsolute(string? url, string baseUrl) =>
        url is null ? null : new Uri(new Uri(baseUrl), url);

    private CastMediaItem Item() => new()
    {
        IndexedFileId = _indexedFileId,
        Title = "Movie",
        Duration = 3600,
        StartPosition = 120
    };

    private void ReturnSession(Uri uri) =>
        _streaming.CreateStreamSessionAsync(
                Arg.Is<CreateStreamSessionRequest>(r => r.IndexedFileId == _indexedFileId),
                Arg.Any<CancellationToken>())
            .Returns(new StreamingSessionDto
            {
                Id = _sessionId,
                IndexedFileId = _indexedFileId,
                PlaybackSettings = new PlaybackSettingsDto(),
                Source = new IndexedFileStreamUri { Uri = uri, MimeType = "application/x-mpegURL" }
            });
}
