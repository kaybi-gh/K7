using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Server.Domain.Enums;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class AudioPlayerServicePlaybackFailureTests
{
    private IStreamUriService _streamUri = null!;
    private IDeviceStorageService _storage = null!;
    private AudioPlayerService _sut = null!;
    private List<PlayerSource> _sources = null!;
    private List<(AudioQueueItem Track, string Reason)> _failures = null!;

    [SetUp]
    public void SetUp()
    {
        _sources = [];
        _failures = [];
        _streamUri = Substitute.For<IStreamUriService>();
        _storage = Substitute.For<IDeviceStorageService>();
        _storage.Get(Arg.Any<PreferenceKey<bool>>(), Arg.Any<bool>())
            .Returns(ci => ci.ArgAt<bool>(1));
        _storage.Get(Arg.Any<PreferenceKey<double>>(), Arg.Any<double>())
            .Returns(ci => ci.ArgAt<double>(1));
        _storage.Get(Arg.Any<PreferenceKey<string?>>(), Arg.Any<string?>())
            .Returns(ci => ci.ArgAt<string?>(1));

        _streamUri.GetOrCreateSessionAsync(
                Arg.Any<Guid>(),
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>())
            .Returns(ci => CreateSession(ci.ArgAt<Guid>(0)));

        _sut = new AudioPlayerService(_streamUri, _storage) { PlaybackRetryDelay = TimeSpan.Zero };
        _sut.SourceChanged += _sources.Add;
        _sut.TrackPlaybackFailed += (track, reason) => _failures.Add((track, reason));
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldRetrySameTrackAtPosition_WhenFirstFailure()
    {
        var tracks = CreateStreamingTracks(2);
        await _sut.PlayTracksAsync(tracks, 0);
        _sut.PlaybackState = PlaybackState.Playing;
        _sut.CurrentTime = 42;

        await _sut.OnPlaybackFailedAsync("media error 4");

        _sut.CurrentIndex.Should().Be(0);
        _sources.Should().HaveCount(2);
        _sources[1].IndexedFileId.Should().Be(tracks[0].IndexedFileId);
        _sources[1].PendingSeekTime.Should().Be(42);
        _failures.Should().BeEmpty();
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldReportAndSkip_WhenRetryFails()
    {
        var tracks = CreateStreamingTracks(2);
        await _sut.PlayTracksAsync(tracks, 0);

        await _sut.OnPlaybackFailedAsync("media error 4");
        await _sut.OnPlaybackFailedAsync("media error 4");

        _sut.CurrentIndex.Should().Be(1);
        _sources.Last().IndexedFileId.Should().Be(tracks[1].IndexedFileId);
        _failures.Should().ContainSingle().Which.Should().Be((tracks[0], "media error 4"));
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldRetryAgain_WhenTrackPlayedOnAfterRetry()
    {
        await _sut.PlayTracksAsync(CreateStreamingTracks(2), 0);
        await _sut.OnPlaybackFailedAsync("network");
        _sut.PlaybackState = PlaybackState.Playing;
        _sut.CurrentTime = 60;

        await _sut.OnPlaybackFailedAsync("network");

        _sut.CurrentIndex.Should().Be(0);
        _failures.Should().BeEmpty();
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldStop_WhenThreeTracksInARowFail()
    {
        await _sut.PlayTracksAsync(CreateStreamingTracks(5), 0);
        _sut.SetRepeat(RepeatMode.All);

        for (var i = 0; i < 10; i++)
            await _sut.OnPlaybackFailedAsync("network");

        _sut.CurrentIndex.Should().Be(2);
        _sut.PlaybackState.Should().Be(PlaybackState.Idle);
        _failures.Should().HaveCount(3);
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldEndAndReloadOnPlay_WhenLastTrackFails()
    {
        await _sut.PlayTracksAsync(CreateStreamingTracks(1), 0);
        await _sut.OnPlaybackFailedAsync("media error 4");
        await _sut.OnPlaybackFailedAsync("media error 4");

        _sut.PlaybackState.Should().Be(PlaybackState.Ended);
        var loads = _sources.Count;

        _sut.Play();

        _sources.Should().HaveCount(loads + 1);
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldNotStartPlayback_WhenPaused()
    {
        await _sut.PlayTracksAsync(CreateStreamingTracks(2), 0);
        _sut.PlaybackState = PlaybackState.Playing;
        _sut.CurrentTime = 30;
        _sut.PlaybackState = PlaybackState.Paused;

        await _sut.OnPlaybackFailedAsync("network");
        _sources.Should().ContainSingle();

        _sut.Play();
        _sources.Should().HaveCount(2);
        _sources[1].PendingSeekTime.Should().Be(30);
    }

    [Test]
    public async Task OnPlaybackFailedAsync_ShouldDropRetry_WhenAnotherTrackIsPickedDuringDelay()
    {
        var tracks = CreateStreamingTracks(3);
        await _sut.PlayTracksAsync(tracks, 0);
        _sut.PlaybackRetryDelay = TimeSpan.FromMilliseconds(100);

        var retry = _sut.OnPlaybackFailedAsync("network");
        await _sut.SkipToIndexAsync(2);
        await retry;

        _sources.Select(s => s.IndexedFileId).Should().Equal(tracks[0].IndexedFileId, tracks[2].IndexedFileId);
    }

    private static StreamingSessionDto CreateSession(Guid indexedFileId)
    {
        var sessionId = Guid.NewGuid();
        return new StreamingSessionDto
        {
            Id = sessionId,
            IndexedFileId = indexedFileId,
            PlaybackSettings = new PlaybackSettingsDto(),
            Source = new IndexedFileStreamUri
            {
                Uri = new Uri($"https://k7.example/stream/{indexedFileId}/{sessionId}"),
                MimeType = "audio/mpeg"
            }
        };
    }

    private static List<AudioQueueItem> CreateStreamingTracks(int count)
    {
        var tracks = new List<AudioQueueItem>(count);
        for (var i = 0; i < count; i++)
        {
            tracks.Add(new AudioQueueItem
            {
                IndexedFileId = Guid.NewGuid(),
                MediaId = Guid.NewGuid(),
                Title = $"Track {i + 1}",
                Artist = "Artist",
                AlbumTitle = "Album",
                Duration = 180
            });
        }

        return tracks;
    }
}
