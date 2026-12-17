using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Shared.Dtos;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class RemoteControlServiceTests
{
    private ICastService _cast = null!;
    private RemoteControlService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _cast = Substitute.For<ICastService>();
        _sut = new RemoteControlService(new K7HubClient(NullLogger<K7HubClient>.Instance), _cast);
        _sut.StartCastSession("Living room", false, "Movie", null, null, null, 3600, 0);
    }

    [TearDown]
    public void TearDown() => _sut.Dispose();

    [Test]
    public void StartCastSession_ShouldEndSession_WhenCastStopsOutsideTheApp()
    {
        _cast.IsCasting.Returns(false);

        _cast.StateChanged += Raise.Event<Action>();

        _sut.IsCastSession.Should().BeFalse();
        _sut.IsControlling.Should().BeFalse();
    }

    [Test]
    public async Task SendSubtitleTrackAsync_ShouldAskCastForNoTrack_WhenOffIsPicked()
    {
        _sut.StartCastSession("Living room", false, "Movie", null, null, null, 3600, 0,
            new CastSessionTracks([], [Subtitle(2)], 0, 2));
        int? requested = 99;
        _sut.CastSubtitleTrackRequested += track =>
        {
            requested = track;
            return Task.FromResult(true);
        };

        await _sut.SendSubtitleTrackAsync(-1);

        requested.Should().BeNull();
        _sut.SelectedSubtitleTrackIndex.Should().BeNull();
    }

    [Test]
    public async Task SendAudioTrackAsync_ShouldRestorePreviousTrack_WhenCastRefuses()
    {
        _sut.StartCastSession("Living room", false, "Movie", null, null, null, 3600, 0,
            new CastSessionTracks([Subtitle(0), Subtitle(1)], [], 0, null));
        _sut.CastAudioTrackRequested += _ => Task.FromResult(false);

        await _sut.SendAudioTrackAsync(1);

        _sut.SelectedAudioTrackIndex.Should().Be(0);
    }

    [Test]
    public void StartCastSession_ShouldKeepSession_WhenReceiverReportsStopWhileStarting()
    {
        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("idle", 0, 0, 1));

        _sut.IsCastSession.Should().BeTrue();
    }

    [Test]
    public void MediaStatusUpdated_ShouldMoveSeekBar_WhenReceiverPlays()
    {
        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("playing", 42, 3600, 1));

        _sut.Position.Should().Be(42);
        _sut.PlaybackState.Should().Be(RemotePlaybackState.Playing);
    }

    [Test]
    public async Task SendSeekAsync_ShouldSeekReceiverAndHoldThumb_WhenReceiverHasNotCaughtUp()
    {
        await _sut.SendSeekAsync(600);
        _cast.MediaStatusUpdated += Raise.Event<Action<CastMediaStatus>>(new CastMediaStatus("playing", 42, 3600, 1));

        await _cast.Received(1).SeekAsync(600);
        _sut.Position.Should().Be(600);
    }

    [Test]
    public async Task SendVolumeAsync_ShouldSetReceiverVolume_WhenCasting()
    {
        await _sut.SendVolumeAsync(0.4);

        await _cast.Received(1).SetVolumeAsync(0.4);
    }

    [Test]
    public void StartCastSession_ShouldKeepSession_WhenCastIsStillActive()
    {
        _cast.IsCasting.Returns(true);

        _cast.StateChanged += Raise.Event<Action>();

        _sut.IsCastSession.Should().BeTrue();
    }

    private static RemoteTrackInfoDto Subtitle(int index) => new() { Index = index, Label = $"Track {index}" };
}
