using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Clients.MAUI.Services;

public class MusicCacheService : IMusicCacheService
{
    private readonly IDownloadManager _downloadManager;
    private readonly IOfflineMediaStore _offlineStore;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDeviceStorageService _deviceStorageService;
    private readonly IConnectivityService _connectivity;
    private readonly ILogger<MusicCacheService> _logger;

    private IAudioPlayerService? _audioPlayerService;
    private bool _subscribed;
    private bool _cacheDownloadsPaused;

    public int LookaheadCount { get; set; } = MusicCachePolicy.DefaultLookaheadWifi;
    public long MaxCacheSizeBytes { get; set; } = 500 * 1024 * 1024; // 500 MB default

    public MusicCacheService(
        IDownloadManager downloadManager,
        IOfflineMediaStore offlineStore,
        IServiceProvider serviceProvider,
        IDeviceStorageService deviceStorageService,
        IConnectivityService connectivity,
        ILogger<MusicCacheService> logger)
    {
        _downloadManager = downloadManager;
        _offlineStore = offlineStore;
        _serviceProvider = serviceProvider;
        _deviceStorageService = deviceStorageService;
        _connectivity = connectivity;
        _logger = logger;

        var isTv = DeviceInfo.Current.Idiom == DeviceIdiom.TV;
        if (isTv)
        {
            LookaheadCount = 0;
            MaxCacheSizeBytes = 0;
        }

        var storedMax = _deviceStorageService.Get(PreferenceKeys.MAX_CACHE_STORAGE_BYTES);
        if (storedMax > 0)
            MaxCacheSizeBytes = storedMax;

        var storedLookahead = _deviceStorageService.Get(PreferenceKeys.CACHE_LOOKAHEAD_WIFI);
        if (storedLookahead > 0)
            LookaheadCount = storedLookahead;
    }

    private IAudioPlayerService AudioPlayerService
    {
        get
        {
            if (_audioPlayerService is null)
            {
                _audioPlayerService = _serviceProvider.GetRequiredService<IAudioPlayerService>();
                if (!_subscribed)
                {
                    _audioPlayerService.QueueChanged += OnQueueChanged;
                    _audioPlayerService.CurrentTrackChanged += OnCurrentTrackChanged;
                    _audioPlayerService.CurrentTimeChanged += OnCurrentTimeChanged;
                    _audioPlayerService.PlaybackStateChanged += OnPlaybackStateChanged;
                    _audioPlayerService.BufferedTimeChanged += OnBufferedTimeChanged;
                    _connectivity.ConnectivityChanged += OnConnectivityChanged;
                    _subscribed = true;
                    SyncCachePauseFromPlaybackState(_audioPlayerService.PlaybackState);
                }
            }

            return _audioPlayerService;
        }
    }

    private bool _initialLookaheadDone;
    private int _lookaheadGeneration;
    private bool _lookaheadStartedForCurrentTrack;

    public async Task<string?> GetCachedTrackPathAsync(Guid indexedFileId, CancellationToken cancellationToken = default)
    {
        _ = AudioPlayerService; // Ensure event subscription is active

        if (!_initialLookaheadDone)
        {
            _initialLookaheadDone = true;
            // Do not prefetch at cold start while a stream may be opening.
        }

        var item = await _offlineStore.GetByIndexedFileIdAsync(indexedFileId, cancellationToken);
        return item is { IsCacheItem: true } && File.Exists(item.MediaLocalPath) ? item.MediaLocalPath : null;
    }

    public async Task InvalidateCacheAsync(CancellationToken cancellationToken = default)
    {
        await _offlineStore.RemoveAllCacheItemsAsync(cancellationToken);
    }

    private void OnQueueChanged()
    {
        _lookaheadStartedForCurrentTrack = false;
        ConsiderLookahead();
    }

    private void OnCurrentTrackChanged(AudioQueueItem? _)
    {
        _lookaheadStartedForCurrentTrack = false;
        SyncCachePauseFromPlaybackState(AudioPlayerService.PlaybackState);
    }

    /// <summary>A download cut by the outage failed: look ahead again for the same track.</summary>
    private void OnConnectivityChanged(bool isOnline)
    {
        if (!isOnline)
            return;

        _lookaheadStartedForCurrentTrack = false;
        ConsiderLookahead();
    }

    private void OnCurrentTimeChanged(double _) => ConsiderLookahead();

    private void OnBufferedTimeChanged(double _) => SyncCachePauseFromPlaybackState(AudioPlayerService.PlaybackState);

    private void OnPlaybackStateChanged(PlaybackState state)
    {
        SyncCachePauseFromPlaybackState(state);
        if (state is PlaybackState.Paused or PlaybackState.Idle or PlaybackState.Ended)
            ConsiderLookahead();
    }

    private void SyncCachePauseFromPlaybackState(PlaybackState state)
    {
        // Cache downloads yield only while the stream is short of data, not for the whole track:
        // pausing during any playback meant a radio playing nonstop never cached anything.
        var audio = AudioPlayerService;
        var pause = MusicCachePolicy.ShouldPauseCacheDownloads(
            state,
            audio.CurrentTime,
            audio.BufferedTime,
            audio.Duration,
            _cacheDownloadsPaused);
        if (pause == _cacheDownloadsPaused)
            return;

        _cacheDownloadsPaused = pause;
        _downloadManager.SetMusicCacheDownloadsPaused(pause);
    }

    private void ConsiderLookahead()
    {
        if (_lookaheadStartedForCurrentTrack)
            return;

        var audio = AudioPlayerService;
        if (!MusicCachePolicy.ShouldStartLookahead(audio.CurrentTime, audio.Duration))
            return;

        _lookaheadStartedForCurrentTrack = true;
        ScheduleCacheLookaheadAsync().FireAndForget(_logger);
    }

    private async Task ScheduleCacheLookaheadAsync()
    {
        var generation = Interlocked.Increment(ref _lookaheadGeneration);
        try
        {
            // Brief settle once the track is under way.
            await Task.Delay(TimeSpan.FromSeconds(2));
            if (generation != _lookaheadGeneration)
                return;

            await CacheLookaheadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Music cache lookahead scheduling failed");
        }
    }

    private async Task CacheLookaheadAsync()
    {
        try
        {
            var effectiveLookahead = GetEffectiveLookaheadCount();
            if (effectiveLookahead <= 0)
            {
                _logger.LogDebug("Music cache lookahead disabled for current network");
                return;
            }

            var queue = AudioPlayerService.Queue;
            var currentIndex = AudioPlayerService.CurrentIndex;

            if (queue.Count == 0 || currentIndex < 0) return;

            if (!await TryMakeRoomAsync(queue, currentIndex, effectiveLookahead))
                return;

            for (var i = 1; i <= effectiveLookahead && currentIndex + i < queue.Count; i++)
            {
                var nextItem = queue[currentIndex + i];
                var alreadyCached = await _offlineStore.IsAvailableOfflineAsync(nextItem.IndexedFileId);
                if (alreadyCached) continue;

                await _downloadManager.EnqueueAsync(new DownloadRequest
                {
                    IndexedFileId = nextItem.IndexedFileId,
                    MediaId = nextItem.MediaId,
                    Title = nextItem.Title,
                    Artist = nextItem.Artist,
                    AlbumTitle = nextItem.AlbumTitle,
                    CoverUrl = nextItem.CoverUrl,
                    MediaType = MediaType.MusicTrack,
                    IsCacheItem = true
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Music cache lookahead failed");
        }
    }

    private async Task<bool> TryMakeRoomAsync(IReadOnlyList<AudioQueueItem> queue, int currentIndex, int lookahead)
    {
        if (MaxCacheSizeBytes <= 0)
            return false;

        var storageInfo = await _offlineStore.GetStorageInfoAsync();
        if (storageInfo.CacheBytes < MaxCacheSizeBytes)
            return true;

        // Previous, current and next tracks may be open in the player.
        var first = Math.Max(0, currentIndex - 1);
        var keep = queue.Skip(first).Take(currentIndex + lookahead + 1 - first).Select(item => item.IndexedFileId).ToHashSet();
        var evicted = MusicCachePolicy.SelectEvictions(await _offlineStore.GetAllAsync(), MaxCacheSizeBytes, keep);
        foreach (var item in evicted)
            await _offlineStore.RemoveAsync(item.IndexedFileId);

        _logger.LogInformation(
            "Music cache full ({CacheBytes}/{MaxBytes} bytes), removed {Count} old track(s)",
            storageInfo.CacheBytes,
            MaxCacheSizeBytes,
            evicted.Count);
        return storageInfo.CacheBytes - evicted.Sum(item => item.FileSize) < MaxCacheSizeBytes;
    }

    private int GetEffectiveLookaheadCount()
    {
        if (_connectivity.IsCellular)
            return _deviceStorageService.Get(PreferenceKeys.CACHE_LOOKAHEAD_MOBILE, MusicCachePolicy.DefaultLookaheadMobile);

        var wifiLookahead = _deviceStorageService.Get(PreferenceKeys.CACHE_LOOKAHEAD_WIFI);
        return wifiLookahead > 0 ? wifiLookahead : LookaheadCount;
    }
}
