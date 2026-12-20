using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class MusicCachePolicyTests
{
    [Test]
    public void ShouldPauseCacheDownloads_ShouldLetDownloadsRun_WhenTheCurrentTrackIsFullyLoaded()
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 240, duration: 240, pausedNow: true)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldPauseCacheDownloads_ShouldLetDownloadsRun_WhenTheStreamIsWellAhead()
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 70, duration: 240, pausedNow: true)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldPauseCacheDownloads_ShouldPause_WhenTheStreamRunsShortOfData()
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 30, duration: 240, pausedNow: false)
            .Should().BeTrue();
    }

    [Test]
    public void ShouldPauseCacheDownloads_ShouldKeepItsState_WhenTheBufferIsBetweenBothThresholds()
    {
        // 20 s ahead: over the pause threshold, under the resume one.
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 40, duration: 240, pausedNow: false)
            .Should().BeFalse();
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 40, duration: 240, pausedNow: true)
            .Should().BeTrue();
    }

    [Test]
    public void ShouldPauseCacheDownloads_ShouldPause_WhenThePlayerIsBuffering()
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Buffering, currentTime: 20, bufferedTime: 240, duration: 240, pausedNow: false)
            .Should().BeTrue();
    }

    [Test]
    public void ShouldPauseCacheDownloads_ShouldPause_WhenThePlayerDoesNotReportItsBuffer()
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(PlaybackState.Playing, currentTime: 20, bufferedTime: 0, duration: 240, pausedNow: false)
            .Should().BeTrue();
    }

    [TestCase(PlaybackState.Paused)]
    [TestCase(PlaybackState.Idle)]
    [TestCase(PlaybackState.Ended)]
    public void ShouldPauseCacheDownloads_ShouldLetDownloadsRun_WhenNothingIsStreaming(PlaybackState state)
    {
        MusicCachePolicy.ShouldPauseCacheDownloads(state, currentTime: 20, bufferedTime: 0, duration: 240, pausedNow: true)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldStartLookahead_ShouldStartEarlyInTheTrack()
    {
        MusicCachePolicy.ShouldStartLookahead(currentTime: 5, duration: 240).Should().BeFalse();
        MusicCachePolicy.ShouldStartLookahead(currentTime: 10, duration: 240).Should().BeTrue();
    }

    [Test]
    public void ShouldStartLookahead_ShouldStartNearTheEnd_WhenTheTrackIsVeryShort()
    {
        MusicCachePolicy.ShouldStartLookahead(currentTime: 8, duration: 9).Should().BeTrue();
    }

    [Test]
    public void ShouldStartLookahead_ShouldWait_WhenPlaybackHasNotStarted()
    {
        MusicCachePolicy.ShouldStartLookahead(currentTime: 0, duration: 240).Should().BeFalse();
        MusicCachePolicy.ShouldStartLookahead(currentTime: 30, duration: 0).Should().BeFalse();
    }

    [Test]
    public void SelectEvictions_ShouldRemoveNothing_WhenUnderLimit()
    {
        MusicCachePolicy.SelectEvictions([Cached(1, 99)], 100, new HashSet<Guid>()).Should().BeEmpty();
    }

    [Test]
    public void SelectEvictions_ShouldRemoveOldestUntilTarget_WhenFull()
    {
        var items = new[] { Cached(3, 40), Cached(1, 30), Cached(2, 30) };

        var evicted = MusicCachePolicy.SelectEvictions(items, 100, new HashSet<Guid>());

        evicted.Should().ContainSingle().Which.Should().Be(items[1]);
    }

    [Test]
    public void SelectEvictions_ShouldKeepDownloadsAndTracksInUse_WhenFull()
    {
        var download = Cached(1, 500) with { IsCacheItem = false };
        var playing = Cached(2, 60);
        var old = Cached(3, 60);

        var evicted = MusicCachePolicy.SelectEvictions([download, playing, old], 100, new HashSet<Guid> { playing.IndexedFileId });

        evicted.Should().ContainSingle().Which.Should().Be(old);
    }

    private static DownloadedMediaItem Cached(int day, long size) => new()
    {
        Id = Guid.NewGuid(),
        IndexedFileId = Guid.NewGuid(),
        MediaId = Guid.NewGuid(),
        MediaType = MediaType.MusicTrack,
        Title = "Track",
        MediaLocalPath = "/music/track",
        FileSize = size,
        DownloadedAt = new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero),
        IsCacheItem = true
    };
}
