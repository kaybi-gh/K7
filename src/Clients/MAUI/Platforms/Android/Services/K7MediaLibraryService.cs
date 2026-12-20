using System.Net.Http;
using System.Net.Http.Headers;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Concurrent.Futures;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using AndroidX.Media3.Session;
using Google.Common.Util.Concurrent;
using K7.Clients.MAUI.Services;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Interfaces;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Log = Android.Util.Log;
using Resource = K7.Clients.MAUI.Resource;

#pragma warning disable XAOBS001 // ResolvableFuture is the only way to create IListenableFuture in .NET Android bindings

namespace K7.Clients.MAUI.Platforms.Android.Services;

[Service(
    Name = "com.k7.maui.K7MediaLibraryService",
    ForegroundServiceType = ForegroundService.TypeMediaPlayback,
    Exported = true)]
[IntentFilter(["androidx.media3.session.MediaLibraryService",
    "android.media.browse.MediaBrowserService"],
    Categories = ["android.intent.category.DEFAULT"])]
public class K7MediaLibraryService : MediaLibraryService,
    MediaLibraryService.MediaLibrarySession.ICallback,
    IPlayerListener
{
    private const string Tag = "K7-MediaLibrary";
    private const string RootId = "k7_root";

    private IExoPlayer? _player;
    private IExoPlayer? _crossfadePlayer;
    private DefaultMediaSourceFactory? _mediaSourceFactory;
    private AudioAttributes? _audioAttributes;
    private K7ForwardingPlayer? _forwardingPlayer;
    private K7VideoSessionPlayer? _videoSessionPlayer;
    private MediaLibrarySession? _session;
    private MediaSession? _videoSession;

    private IMediaBrowseService? _mediaBrowseService;
    private IAudioPlayerService? _audioPlayerService;
    private IPlayerService? _playerService;
    private IStreamUriService? _streamUriService;
    private IK7ServerService? _k7ServerService;
    private IRatingService? _ratingService;
    private IUserRatingSync? _userRatings;
    private IPlaybackJournal? _playbackJournal;
    private IConnectivityService? _connectivity;
    private ILocalUserService? _localUsers;
    private IStringLocalizer<MediaBrowseService>? _localizer;
    private DefaultHttpDataSource.Factory? _httpDataSourceFactory;
    private readonly AndroidAudioEqualizer _audioEqualizer = new();
    private CancellationTokenSource? _fadeCts;
    private bool _crossfadeInProgress;
    private bool _sessionOnIncoming;
    private string? _gaplessPrebufferedUrl;
    private float _loudnessLinearGain = 1f;

    private volatile bool _updatingFromPlayer;
    private volatile bool _isVideoMode;
    private bool _videoSessionAdded;
    private bool _syncingFromExoPlayer;
    private IList<MediaItem>? _resolvedQueueMediaItems;
    private readonly HashSet<Guid> _radioMediaIdsOnPlayer = [];
    private readonly SemaphoreSlim _radioPlaylistSync = new(1, 1);
    private bool _radioNativePlaylistEnabled;
    private bool _radioAwaitingMedia3Playlist;
    private bool _radioAppending;
    private bool _ignorePlayerEnded;
    private bool _restoredPrepareInProgress;
    private CancellationTokenSource? _radioSyncDebounceCts;
    private CancellationTokenSource? _radioFillCts;
    private static readonly TimeSpan RadioPlaylistSyncDebounce = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan RadioExtraUriBudget = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan RadioFillRetry = TimeSpan.FromMilliseconds(350);
    private const int RadioFillMaxAttempts = 16;
    private Task _headlessReady = Task.CompletedTask;
    private ICustomAuthenticationStateProvider? _authEvents;
    private int _streamAuthRecoveryCount;
    private const int MaxStreamAuthRecoveries = 3;
    private const int ExoErrorCodeIoBadHttpStatus = 2004;
    private ILogger? _logger;
    private CancellationTokenSource? _networkRetryCts;
    private bool _networkRecovering;
    private bool _pausedDuringNetworkLoss;
    private int _networkRetryAttempt;
    private DateTime _networkLostAtUtc;
    private static readonly TimeSpan NetworkBackDelay = TimeSpan.FromSeconds(1);

    private static readonly Type[] WarmUpServiceTypes =
    [
        typeof(IMediaBrowseService),
        typeof(IAudioPlayerService),
        typeof(IPlayerService),
        typeof(IStreamUriService),
        typeof(IK7ServerService),
        typeof(IRatingService),
        typeof(IUserRatingSync),
        typeof(IPlaybackJournal),
        typeof(IConnectivityService),
        typeof(ILocalUserService),
        typeof(IStringLocalizer<MediaBrowseService>)
    ];

    /// <summary>
    /// Resolves the singletons <see cref="InitializeService"/> needs. MainActivity calls this on
    /// a worker thread before StartService so OnCreate (main thread) only builds the Media3
    /// objects. Each resolve is isolated: a constructor that fails here is retried in OnCreate.
    /// </summary>
    /// <summary>
    /// True between OnCreate and OnDestroy. Android stops a started service that is no longer
    /// in the foreground (paused music, app in the background): MainActivity restarts it on
    /// resume so the transport controls have a player again.
    /// </summary>
    public static bool IsRunning { get; private set; }

    public static void WarmUpDependencies()
    {
        var services = IPlatformApplication.Current?.Services;
        if (services is null)
            return;

        MauiStartupTrace.Mark("MediaLibrary-warmup-start");
        foreach (var type in WarmUpServiceTypes)
        {
            try
            {
                _ = services.GetService(type);
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Warm-up of {type.Name} failed: {ex.Message}");
            }
        }

        MauiStartupTrace.Mark("MediaLibrary-warmup-end");
    }

    public override void OnCreate()
    {
        MauiStartupTrace.Mark("MediaLibrary-OnCreate-start");
        base.OnCreate();
        Log.Info(Tag, "K7MediaLibraryService created");
        TryInitializeService();
        IsRunning = true;
        MauiStartupTrace.Mark("MediaLibrary-OnCreate-end");
    }

    public override MediaLibrarySession? OnGetSessionFromMediaLibraryService(
        MediaSession.ControllerInfo? controllerInfo)
    {
        TryInitializeService();
        return _session;
    }

    public override MediaSession? OnGetSession(MediaSession.ControllerInfo? controllerInfo)
    {
        TryInitializeService();
        return _session;
    }

    private bool TryInitializeService()
    {
        if (_session is not null)
            return true;

        try
        {
            InitializeService();
            return _session is not null;
        }
        catch (Exception ex)
        {
            Log.Error(Tag, $"K7MediaLibraryService initialization failed: {ex}");
            return false;
        }
    }

    private void InitializeService()
    {
        if (_session is not null)
            return;

        var services = IPlatformApplication.Current?.Services;
        if (services is null)
        {
            Log.Error(Tag, "DI container not available");
            return;
        }

        _mediaBrowseService = services.GetRequiredService<IMediaBrowseService>();
        _audioPlayerService = services.GetRequiredService<IAudioPlayerService>();
        _playerService = services.GetRequiredService<IPlayerService>();
        _streamUriService = services.GetRequiredService<IStreamUriService>();
        _k7ServerService = services.GetRequiredService<IK7ServerService>();
        _ratingService = services.GetRequiredService<IRatingService>();
        _userRatings = services.GetRequiredService<IUserRatingSync>();
        _playbackJournal = services.GetRequiredService<IPlaybackJournal>();
        _logger = services.GetService<ILoggerFactory>()?.CreateLogger<K7MediaLibraryService>();
        _connectivity = services.GetRequiredService<IConnectivityService>();
        _localUsers = services.GetRequiredService<ILocalUserService>();
        _localizer = services.GetRequiredService<IStringLocalizer<MediaBrowseService>>();
        MauiStartupTrace.Mark("MediaLibrary-services-resolved");

        // Service may start from Android Auto before App.CreateWindow applies the URL.
        // HTTP base address only: OpenIddict registration runs on a worker thread through
        // PrepareHeadlessSessionAsync (EnsureHeavyWorkAsync), never on this main-thread path.
        EnsureServerBaseAddress();
        SubscribeToAuthEvents(services);
        _headlessReady = PrepareHeadlessSessionAsync();
        MauiStartupTrace.Mark("MediaLibrary-base-address");

        _httpDataSourceFactory = new DefaultHttpDataSource.Factory();
        UpdateAuthHeaders();

        var dataSourceFactory = new ResolvingDataSource.Factory(
            new DefaultDataSource.Factory(this, _httpDataSourceFactory),
            new CachedTrackResolver(services.GetRequiredService<IOfflineMediaStore>(), _streamUriService, _logger));
        _mediaSourceFactory = new DefaultMediaSourceFactory(this as Context);
        _mediaSourceFactory.SetDataSourceFactory(dataSourceFactory);
        _mediaSourceFactory.SetLoadErrorHandlingPolicy(new AndroidAudioStreaming.LoadErrorPolicy());

        _audioAttributes = new AudioAttributes.Builder()!
            .SetUsage((int)global::Android.Media.AudioUsageKind.Media)!
            .SetContentType((int)global::Android.Media.AudioContentType.Music)!
            .Build()!;

        _player = CreateExoPlayer(handleAudioFocus: true);
        _crossfadePlayer = CreateExoPlayer(handleAudioFocus: false);
        MauiStartupTrace.Mark("MediaLibrary-players-created");

        _player.AddListener(this);

        // Session metadata is the incoming player during crossfade (the title on
        // the notification). Next/Previous must skip relative to that title.
        _forwardingPlayer = new K7ForwardingPlayer(
            _player,
            hasNext: () => _audioPlayerService.CurrentIndex < _audioPlayerService.Queue.Count - 1,
            hasPrevious: () => _audioPlayerService.CurrentIndex > 0 || _audioPlayerService.CurrentTime > 3,
            onSeekToNext: () => QueueUserSkip(() => _audioPlayerService.NextAsync()),
            onSeekToPrevious: () => QueueUserSkip(() => _audioPlayerService.PreviousAsync()),
            getShuffle: () => _audioPlayerService.Shuffle,
            setShuffle: enabled => _audioPlayerService.SetShuffle(enabled),
            getRepeat: () => AndroidAutoPlaybackCommands.ToMedia3Repeat(_audioPlayerService.Repeat),
            setRepeat: mode => _audioPlayerService.SetRepeat(AndroidAutoPlaybackCommands.FromMedia3Repeat(mode)),
            isWaitingForNetwork: () => _networkRecovering || _pausedDuringNetworkLoss,
            onStop: EndNetworkRecovery);

        _videoSessionPlayer = new K7VideoSessionPlayer(MainLooper!, _playerService);

        // PendingIntent to open the app when notification is tapped
        var launchIntent = new Intent(this, typeof(MainActivity));
        launchIntent.SetAction(Intent.ActionMain);
        launchIntent.AddCategory(Intent.CategoryLauncher);
        launchIntent.PutExtra("open_fullscreen_player", true);
        var pendingIntent = PendingIntent.GetActivity(
            this, 0, launchIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

        // Android Auto resets browse/queue scroll on every playback-state push.
        // Disable Media3 periodic position updates so the queue stays scrollable
        // (workaround for AA companion bug; see androidx/media#2192).
        _session = new MediaLibrarySession.Builder(this, _forwardingPlayer, this)!
            .SetSessionActivity(pendingIntent)!
            .SetPeriodicPositionUpdateEnabledBuilder(false)!
            .Build()!;

        _videoSession = new MediaSession.Builder(this, _videoSessionPlayer)!
            .SetSessionActivity(pendingIntent)!
            .SetId("k7_video")!
            .Build()!;
        MauiStartupTrace.Mark("MediaLibrary-sessions-built");

        // Explicitly register the session with the base MediaSessionService so
        // the notification manager observes player state changes. Without this,
        // onGetSession() returns null during base.OnCreate() (session not yet created).
        AddSession(_session);

        // Set notification provider with custom channel
        var notifBuilder = new DefaultMediaNotificationProvider.Builder(this);
        notifBuilder.SetNotificationId(1001);
        notifBuilder.SetChannelId("k7_media_playback");
        var notificationProvider = notifBuilder.Build()!;
        notificationProvider.SetSmallIcon(Resource.Drawable.ic_notification);
        SetMediaNotificationProvider(notificationProvider);

        SubscribeToAudioPlayerEvents();
        SubscribeToVideoPlayerEvents();
        _connectivity.ConnectivityChanged += OnConnectivityChanged;

        if (_audioPlayerService is not null)
            _audioEqualizer.UpdateSettings(_audioPlayerService.EqEnabled, _audioPlayerService.EqBands);

        _ = AdoptExistingSessionAsync();
    }

    public override void OnDestroy()
    {
        IsRunning = false;
        FlushMusicSession();
        EndNetworkRecovery();
        if (_connectivity is not null)
            _connectivity.ConnectivityChanged -= OnConnectivityChanged;
        UnsubscribeFromAuthEvents();
        UnsubscribeFromAudioPlayerEvents();
        UnsubscribeFromVideoPlayerEvents();
        CancelRadioPlaylistSyncDebounce();
        CancelRadioPlaylistFill();
        _fadeCts?.Cancel();
        _fadeCts?.Dispose();
        _fadeCts = null;
        _audioEqualizer.Dispose();
        _radioPlaylistSync.Dispose();
        _videoSession?.Release();
        _session?.Release();
        _player?.RemoveListener(this);
        _crossfadePlayer?.RemoveListener(this);
        _player?.Release();
        _crossfadePlayer?.Stop();
        _crossfadePlayer?.Release();
        _forwardingPlayer = null;
        _videoSession = null;
        _session = null;
        _player = null;
        _crossfadePlayer = null;
        base.OnDestroy();
        Log.Info(Tag, "K7MediaLibraryService destroyed");
    }

    private IExoPlayer CreateExoPlayer(bool handleAudioFocus)
    {
#pragma warning disable CS0618 // IMediaSourceFactory marked obsolete in .NET Android bindings but is the correct Media3 API
        var player = new ExoPlayerBuilder(this)!
            .SetMediaSourceFactory(_mediaSourceFactory as AndroidX.Media3.ExoPlayer.Source.IMediaSourceFactory)!
            .SetAudioAttributes(_audioAttributes!, handleAudioFocus)!
            .SetHandleAudioBecomingNoisy(true)!
            .SetWakeMode(AndroidX.Media3.Common.C.WakeModeLocal)!
            .SetLoadControl(AndroidAudioStreaming.CreateLoadControl())!
            .Build()!;
#pragma warning restore CS0618
        DisableAudioOffload(player);
        return player;
    }

    private static void DisableAudioOffload(IExoPlayer exo)
    {
        try
        {
            var builder = exo.TrackSelectionParameters?.BuildUpon();
            if (builder is null)
                return;

            var offload = new TrackSelectionParameters.AudioOffloadPreferences.Builder()!
                .SetAudioOffloadMode(TrackSelectionParameters.AudioOffloadPreferences.AudioOffloadModeDisabled)!
                .Build();
            builder.SetAudioOffloadPreferences(offload);
            exo.TrackSelectionParameters = builder.Build();
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Failed to disable audio offload: {ex.Message}");
        }
    }

    private void QueueUserSkip(Func<Task> skip)
    {
        // Post after Media3 finishes HandleSeek so session state is not an optimistic
        // next-item overlay on a single-item player (title changes, URI stays).
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_crossfadeInProgress)
                CancelCrossfadeForUserSkip();

            try
            {
                await skip();
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"User skip failed: {ex.Message}");
            }
        });
    }

    public override IBinder? OnBind(Intent? intent)
    {
        return base.OnBind(intent);
    }

    // --- IPlayerListener: ExoPlayer state -> IAudioPlayerService / IPlayerService ---

    public void OnPlaybackStateChanged(int playbackState)
    {
        if (_isVideoMode) return; // Video mode ignores ExoPlayer playback state for audio
        if (_audioPlayerService is null) return;

        try
        {
            // Restored session prepared paused: the shared PlaybackState setter ignores Paused
            // while Buffering, so reporting this prepare as Buffering left the mini player on a
            // spinner instead of the Play button. Stay on Paused until the player is ready.
            if (_restoredPrepareInProgress)
            {
                if (playbackState == 2)
                    return;

                _restoredPrepareInProgress = false;
            }

            // Player state constants: Idle=1, Buffering=2, Ready=3, Ended=4
            // Single-item Blazor playback has no ExoPlayer playlist, so STATE_ENDED
            // must drive queue advance (same as iOS DidPlayToEndTime -> OnTrackEndedAsync).
            // Multi-item Android Auto playlists auto-advance via OnMediaItemTransition instead;
            // STATE_ENDED only fires after the last playlist item.
            if (playbackState == 3)
            {
                _ignorePlayerEnded = false;
                _streamAuthRecoveryCount = 0;
                EndNetworkRecovery();
                TryCompleteRadioPlaylistHandoff();
            }

            if (playbackState == 4)
            {
                if (_ignorePlayerEnded)
                    return;

                if (_crossfadeInProgress)
                {
                    // Outgoing track finished during the blend. Incoming is already
                    // audible; do not reload it onto this player (that cut is the bug).
                    TransferPlaybackFocusToIncoming();
                    return;
                }

                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    try
                    {
                        await _audioPlayerService.OnTrackEndedAsync();
                    }
                    catch (Exception ex)
                    {
                        Log.Error(Tag, $"OnTrackEndedAsync failed: {ex.Message}");
                    }
                });
                return;
            }

            _updatingFromPlayer = true;
            _audioPlayerService.PlaybackState = playbackState switch
            {
                3 => _player?.IsPlaying == true
                    ? PlaybackState.Playing
                    : PlaybackState.Paused,
                2 => PlaybackState.Buffering,
                _ => PlaybackState.Idle,
            };
            _updatingFromPlayer = false;
        }
        catch (Exception ex)
        {
            _updatingFromPlayer = false;
            Log.Error(Tag, $"OnPlaybackStateChanged failed: {ex.Message}");
        }
    }

    public void OnIsPlayingChanged(bool isPlaying)
    {
        if (_isVideoMode) return; // Video mode handled by K7VideoSessionPlayer
        if (_audioPlayerService is null) return;

        // Track end reports isPlaying=false alongside STATE_ENDED; let OnTrackEndedAsync
        // own the transition so we do not overwrite with Paused and race NextAsync.
        // During crossfade the outgoing player ending must not flip UI to Paused.
        if (!isPlaying && (_crossfadeInProgress || _player?.PlaybackState == 4))
            return;

        try
        {
            _updatingFromPlayer = true;
            _audioPlayerService.PlaybackState = isPlaying
                ? PlaybackState.Playing
                : PlaybackState.Paused;
            _updatingFromPlayer = false;

            if (isPlaying)
                StartPositionUpdates();
            else
                StopPositionUpdates();
        }
        catch (Exception ex)
        {
            _updatingFromPlayer = false;
            Log.Error(Tag, $"OnIsPlayingChanged failed: {ex.Message}");
        }
    }

    public void OnPlayerError(PlaybackException? error)
    {
        if (error is null)
            return; // Media3 also reports the error being cleared

        LogPlayerError(error);
        _ignorePlayerEnded = false;
        _restoredPrepareInProgress = false;
        if (_crossfadeInProgress)
            return;

        HandlePlayerError(error);
    }

    public void OnPlayWhenReadyChanged(bool playWhenReady, int reason)
    {
        if (_isVideoMode)
            return;

        if (!playWhenReady && _networkRecovering)
        {
            // Paused while waiting for the network: the player is idle, so no other callback
            // reports it. The session shows a paused track instead of the error.
            EndNetworkRecovery();
            _pausedDuringNetworkLoss = true;
            ForceAudioIdle();
            _forwardingPlayer?.NotifyQueueChanged();
        }
        else if (playWhenReady)
        {
            TryPrepareAfterError();
        }
    }

    private void HandlePlayerError(PlaybackException error)
    {
        if (TryRecoverFromNetworkLoss(error))
            return;

        EndNetworkRecovery();
        if (TryRecoverUnauthorizedPlayback(error))
            return;

        ForceAudioIdle();
        TryCompleteRadioPlaylistHandoff(requireItems: false);
    }

    private void LogPlayerError(PlaybackException error) =>
        _logger?.LogWarning(
            "Audio player error {Code} {CodeName} http={HttpStatus} online={Online} positionMs={PositionMs} causes={Causes}",
            error.ErrorCode,
            PlaybackException.GetErrorCodeName(error.ErrorCode),
            AndroidAudioStreaming.GetHttpStatus(error),
            _connectivity?.IsOnline,
            _player?.CurrentPosition,
            AndroidAudioStreaming.DescribeCauses(error));

    /// <summary>The PlaybackState setter ignores Idle while Buffering, which would spin forever.</summary>
    private void ForceAudioIdle()
    {
        _updatingFromPlayer = true;
        _audioPlayerService?.ForceIdle();
        _updatingFromPlayer = false;
    }

    // --- Network loss: keep the track and its position, retry until the stream loads again ---

    private bool TryRecoverFromNetworkLoss(PlaybackException error)
    {
        if (_isVideoMode || _player is not { PlayWhenReady: true, MediaItemCount: > 0 })
            return false;
        if (!AndroidAudioRecoveryPolicy.IsTransient(error.ErrorCode, AndroidAudioStreaming.GetHttpStatus(error)))
            return false;

        if (!_networkRecovering)
        {
            _networkLostAtUtc = DateTime.UtcNow;
            _networkRetryAttempt = 0;
        }

        _networkRetryAttempt++;
        var delay = AndroidAudioRecoveryPolicy.NextDelay(_networkRetryAttempt, DateTime.UtcNow - _networkLostAtUtc);
        if (delay is null)
        {
            _logger?.LogWarning("Audio stream still unreachable after {Attempts} retries, giving up", _networkRetryAttempt);
            return false;
        }

        _networkRecovering = true;
        _pausedDuringNetworkLoss = false;
        if (_audioPlayerService is not null)
        {
            _updatingFromPlayer = true;
            _audioPlayerService.PlaybackState = PlaybackState.Buffering;
            _updatingFromPlayer = false;
        }

        _forwardingPlayer?.NotifyQueueChanged();
        ScheduleNetworkRetry(delay.Value);
        return true;
    }

    private void OnConnectivityChanged(bool isOnline)
    {
        if (!isOnline)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_networkRecovering)
                ScheduleNetworkRetry(NetworkBackDelay);
        });
    }

    private void ScheduleNetworkRetry(TimeSpan delay)
    {
        CancelNetworkRetry();
        var cts = new CancellationTokenSource();
        _networkRetryCts = cts;
        _ = RetryAfterNetworkLossAsync(delay, cts.Token);
    }

    private async Task RetryAfterNetworkLossAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (cancellationToken.IsCancellationRequested || !_networkRecovering || _isVideoMode)
                    return;

                TryPrepareAfterError();
            });
        }
        catch (System.OperationCanceledException)
        {
            // superseded, paused or playing again
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Audio retry after a network loss failed");
        }
    }

    /// <summary>
    /// A player stopped by an error keeps its items and position, but Play alone does nothing
    /// until it is prepared again.
    /// </summary>
    private void TryPrepareAfterError()
    {
        if (_player is not { PlaybackState: Media3SessionPlaybackState.Idle, MediaItemCount: > 0, PlayerError: not null })
            return;

        UpdateAuthHeaders();
        _pausedDuringNetworkLoss = false;
        _player.Prepare();
    }

    private void CancelNetworkRetry()
    {
        _networkRetryCts?.Cancel();
        _networkRetryCts?.Dispose();
        _networkRetryCts = null;
    }

    private void EndNetworkRecovery()
    {
        CancelNetworkRetry();
        _networkRecovering = false;
        _pausedDuringNetworkLoss = false;
        _networkRetryAttempt = 0;
    }

    public void OnMediaItemTransition(MediaItem? mediaItem, int reason)
    {
        if (_isVideoMode) return;
        if (_audioPlayerService is null || _player is null) return;

        var duration = _player.Duration;
        if (duration > 0)
        {
            _updatingFromPlayer = true;
            _audioPlayerService.Duration = duration / 1000.0;
            _updatingFromPlayer = false;
        }

        // Auto-advance (reason=1) or controller skip/seek (reason=2): ExoPlayer already
        // moved. Sync the in-memory queue without LoadAndPlayCurrentAsync / SourceChanged.
        // Skip while soft-crossfading - the queue index was already advanced.
        // Playlist replaced (reason=3): radio fast-start returns one item, then Media3
        // can set that list after we already appended. Re-read the player and refill.
        // Ignore our own AddMediaItems so we do not cancel an in-flight fill.
        if (reason == 3)
        {
            if (!_radioAppending)
            {
                TryCompleteRadioPlaylistHandoff();
                ReconcileRadioNativePlaylist();
            }
            return;
        }

        if ((reason == 1 || reason == 2) && !_crossfadeInProgress
            && _player.MediaItemCount > 1)
        {
            TryCompleteRadioPlaylistHandoff();
            MainThread.BeginInvokeOnMainThread(() =>
            {
                _syncingFromExoPlayer = true;
                try
                {
                    SyncQueueIndexFromPlayer(mediaItem);
                }
                finally
                {
                    _syncingFromExoPlayer = false;
                }
            });
        }
    }

    public void OnAudioSessionIdChanged(int audioSessionId)
    {
        if (_isVideoMode)
        {
            _audioEqualizer.Detach();
            return;
        }

        _audioEqualizer.Attach(audioSessionId);
    }

    // --- IAudioPlayerService events -> ExoPlayer ---

    private void SubscribeToAudioPlayerEvents()
    {
        if (_audioPlayerService is null) return;

        _audioPlayerService.SourceChanged += OnSourceChanged;
        _audioPlayerService.PlayRequested += OnPlayRequested;
        _audioPlayerService.PauseRequested += OnPauseRequested;
        _audioPlayerService.StopRequested += OnStopRequested;
        _audioPlayerService.SeekRequested += OnSeekRequested;
        _audioPlayerService.CurrentTrackChanged += OnCurrentTrackChanged;
        _audioPlayerService.QueueChanged += OnQueueChanged;
        _audioPlayerService.ActiveRadioChanged += OnActiveRadioChanged;
        _audioPlayerService.EqSettingsChanged += OnEqSettingsChanged;
        _audioPlayerService.FadeOutRequested += OnFadeOutRequested;
        _audioPlayerService.FadeResetRequested += OnFadeResetRequested;
        _audioPlayerService.CrossfadeRequested += OnCrossfadeRequested;
        _audioPlayerService.GaplessPrebufferRequested += OnGaplessPrebufferRequested;
        _audioPlayerService.LoudnessSettingsChanged += OnLoudnessSettingsChanged;
        _audioPlayerService.ShuffleChanged += OnShuffleOrRepeatChanged;
        _audioPlayerService.RepeatModeChanged += OnRepeatModeChanged;
        if (_userRatings is not null)
            _userRatings.Changed += OnUserRatingChanged;
        RefreshLoudnessGain();
        RefreshCustomActions();
    }

    private void UnsubscribeFromAudioPlayerEvents()
    {
        if (_audioPlayerService is null) return;

        _audioPlayerService.SourceChanged -= OnSourceChanged;
        _audioPlayerService.PlayRequested -= OnPlayRequested;
        _audioPlayerService.PauseRequested -= OnPauseRequested;
        _audioPlayerService.StopRequested -= OnStopRequested;
        _audioPlayerService.SeekRequested -= OnSeekRequested;
        _audioPlayerService.CurrentTrackChanged -= OnCurrentTrackChanged;
        _audioPlayerService.QueueChanged -= OnQueueChanged;
        _audioPlayerService.ActiveRadioChanged -= OnActiveRadioChanged;
        _audioPlayerService.EqSettingsChanged -= OnEqSettingsChanged;
        _audioPlayerService.FadeOutRequested -= OnFadeOutRequested;
        _audioPlayerService.FadeResetRequested -= OnFadeResetRequested;
        _audioPlayerService.CrossfadeRequested -= OnCrossfadeRequested;
        _audioPlayerService.GaplessPrebufferRequested -= OnGaplessPrebufferRequested;
        _audioPlayerService.LoudnessSettingsChanged -= OnLoudnessSettingsChanged;
        _audioPlayerService.ShuffleChanged -= OnShuffleOrRepeatChanged;
        _audioPlayerService.RepeatModeChanged -= OnRepeatModeChanged;
        if (_userRatings is not null)
            _userRatings.Changed -= OnUserRatingChanged;
    }

    private void OnShuffleOrRepeatChanged(bool _) => RefreshCustomActions();

    private void OnRepeatModeChanged(RepeatMode _) => RefreshCustomActions();

    private void OnUserRatingChanged(Guid mediaId, int? _)
    {
        if (_audioPlayerService?.CurrentPlayingTrack?.MediaId == mediaId)
            RefreshCustomActions();
    }

    private void OnEqSettingsChanged()
    {
        if (_audioPlayerService is null) return;
        _audioEqualizer.UpdateSettings(_audioPlayerService.EqEnabled, _audioPlayerService.EqBands);
    }

    private void OnLoudnessSettingsChanged() => RefreshLoudnessGain(applyToPlayer: true);

    private void RefreshLoudnessGain(bool applyToPlayer = false)
    {
        if (_audioPlayerService is null) return;

        var track = _audioPlayerService.CurrentTrack;
        var linear = LoudnessGainHelper.ComputeLinearGain(
            _audioPlayerService.LoudnessEnabled,
            _audioPlayerService.LoudnessTargetLufs,
            _audioPlayerService.LoudnessPreampDb,
            track?.LoudnessLufs,
            track?.ReplayGainTrackGain);
        _loudnessLinearGain = (float)LoudnessGainHelper.ApplySoftLimiter(linear, _audioPlayerService.LimiterEnabled);

        if (applyToPlayer && !_crossfadeInProgress)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_player is not null)
                    _player.Volume = _loudnessLinearGain;
            });
        }
    }

    private async Task OnGaplessPrebufferRequested(PlayerSource source)
    {
        if (_isVideoMode || _crossfadePlayer is null || string.IsNullOrEmpty(source.Url)) return;

        UpdateAuthHeaders();
        _gaplessPrebufferedUrl = source.Url;
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            PreparePlayerWithSource(_crossfadePlayer, source, volume: 0f, playWhenReady: false);
        });
    }

    private async Task OnCrossfadeRequested(PlayerSource source, double durationSeconds)
    {
        if (_isVideoMode || _player is null || _crossfadePlayer is null || string.IsNullOrEmpty(source.Url))
            return;

        _crossfadeInProgress = true;
        _fadeCts?.Cancel();
        _fadeCts?.Dispose();
        _fadeCts = new CancellationTokenSource();
        var ct = _fadeCts.Token;
        var peak = _loudnessLinearGain;

        try
        {
            UpdateAuthHeaders();

            var alreadyPrepared = string.Equals(_gaplessPrebufferedUrl, source.Url, StringComparison.Ordinal);
            if (!alreadyPrepared)
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    PreparePlayerWithSource(_crossfadePlayer, source, volume: 0f, playWhenReady: false);
                    // Bind before WaitUntilReady so an early outgoing ENDED cannot
                    // disable lock-screen Next on the dying player.
                    BindSessionToIncoming();
                });
                await WaitUntilReadyAsync(_crossfadePlayer, ct);
            }
            else
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    ApplyNowPlayingMetadata(_crossfadePlayer, _audioPlayerService?.CurrentTrack);
                    BindSessionToIncoming();
                });
            }

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                _crossfadePlayer.Volume = 0f;
                _crossfadePlayer.PlayWhenReady = true;
                _crossfadePlayer.Play();
            });

            await EqualPowerCrossfadeAsync(_player, _crossfadePlayer, Math.Max(0.25, durationSeconds), peak, ct);

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (_crossfadePlayer is not null)
                    _crossfadePlayer.Volume = peak;
                PromoteIncomingInPlace();
            });

            _gaplessPrebufferedUrl = null;
        }
        catch (System.OperationCanceledException)
        {
            // superseded by reset or a newer fade
        }
        finally
        {
            _crossfadeInProgress = false;
            _audioPlayerService?.NotifyCrossfadeCompleted();
        }
    }

    private static async Task WaitUntilReadyAsync(IExoPlayer player, CancellationToken ct)
    {
        // Player.StateReady = 3
        for (var i = 0; i < 100; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (player.PlaybackState == 3)
                return;
            await Task.Delay(50, ct);
        }
    }

    private async Task EqualPowerCrossfadeAsync(
        IExoPlayer outgoing,
        IExoPlayer incoming,
        double durationSeconds,
        float peakVolume,
        CancellationToken ct)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(durationSeconds * 20));
        var stepMs = Math.Max(1, (int)(durationSeconds * 1000 / steps));

        for (var i = 1; i <= steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            var ratio = i / (float)steps;
            var fadeOut = (float)(Math.Cos(ratio * Math.PI / 2.0) * peakVolume);
            var fadeIn = (float)(Math.Sin(ratio * Math.PI / 2.0) * peakVolume);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                outgoing.Volume = fadeOut;
                incoming.Volume = fadeIn;
            });
            await Task.Delay(stepMs, ct);
        }
    }

    private async Task OnFadeOutRequested(double durationSeconds)
    {
        if (_isVideoMode || _player is null) return;

        _fadeCts?.Cancel();
        _fadeCts?.Dispose();
        _fadeCts = new CancellationTokenSource();
        var ct = _fadeCts.Token;

        try
        {
            await FadePlayerVolumeAsync(_loudnessLinearGain, 0f, Math.Max(0.25, durationSeconds), ct);
        }
        catch (System.OperationCanceledException)
        {
            // superseded by reset or a newer fade
        }
    }

    private async Task FadePlayerVolumeAsync(float from, float to, double durationSeconds, CancellationToken ct)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(durationSeconds * 20));
        var stepMs = Math.Max(1, (int)(durationSeconds * 1000 / steps));

        for (var i = 1; i <= steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            var t = i / (float)steps;
            var volume = from + ((to - from) * t);
            var player = _player;
            if (player is null) return;
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_player is not null)
                    _player.Volume = volume;
            });
            await Task.Delay(stepMs, ct);
        }
    }

    private Task OnFadeResetRequested()
    {
        _fadeCts?.Cancel();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_player is not null)
                _player.Volume = _loudnessLinearGain;
        });
        return Task.CompletedTask;
    }

    private void PreparePlayerWithSource(IExoPlayer player, PlayerSource source, float volume, bool playWhenReady)
    {
        if (string.IsNullOrEmpty(source.Url)) return;

        var uri = source.Url.Contains("://") ? source.Url : $"file://{source.Url}";
        var itemBuilder = new MediaItem.Builder().SetUri(uri)!;
        if (source.IndexedFileId is { } indexedFileId)
            itemBuilder.SetCustomCacheKey(indexedFileId.ToString());

        // Gapless prebuffer prepares the next URL while CurrentTrack is still the
        // outgoing title. Resolve by source MediaId / IndexedFileId so Android Auto
        // and the notification get the incoming cover from the first blend.
        var track = AudioPlayerSourceTrack.Resolve(
            _audioPlayerService?.Queue,
            source,
            _audioPlayerService?.CurrentTrack,
            _pendingTrack);
        if (track is not null)
        {
            itemBuilder.SetMediaId(track.MediaId.ToString())!
                .SetMediaMetadata(BuildTrackMetadata(track)!);
        }

        player.Volume = volume;
        player.SetMediaItem(itemBuilder.Build()!);
        player.Prepare();
        if (source.TryConsumePendingSeek(out var startSeconds))
            player.SeekTo((long)(startSeconds * 1000));
        player.PlayWhenReady = playWhenReady;
    }

    private MediaMetadata BuildTrackMetadata(AudioQueueItem track)
    {
        var metadataBuilder = new MediaMetadata.Builder()
            .SetTitle(track.Title)!
            .SetArtist(track.Artist)!
            .SetAlbumTitle(track.AlbumTitle)!
            .SetIsPlayable(Java.Lang.Boolean.ValueOf(true))!
            .SetMediaType(Java.Lang.Integer.ValueOf((int)MediaMetadata.MediaTypeMusic))!;

        if (track.CoverUrl is not null)
            SetPlayerArtwork(metadataBuilder, track.CoverUrl);

        return metadataBuilder.Build()!;
    }

    private void SyncNowPlayingMetadata(AudioQueueItem? track) =>
        ApplyNowPlayingMetadata(_player, track);

    private void ApplyNowPlayingMetadata(IExoPlayer? player, AudioQueueItem? track)
    {
        if (player is null || track is null || _isVideoMode)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var current = player.CurrentMediaItem;
                if (current is null)
                    return;

                var index = player.CurrentMediaItemIndex;
                if (index < 0)
                    return;

                var mediaId = track.MediaId.ToString();
                var currentTitle = current.MediaMetadata?.Title?.ToString();
                if (string.Equals(current.MediaId, mediaId, StringComparison.Ordinal)
                    && string.Equals(currentTitle, track.Title, StringComparison.Ordinal))
                    return;

                var updated = current.BuildUpon()!
                    .SetMediaId(mediaId)!
                    .SetMediaMetadata(BuildTrackMetadata(track))!
                    .Build()!;

                player.ReplaceMediaItem(index, updated);
                _forwardingPlayer?.NotifyQueueChanged();
                Log.Info(Tag, $"Now-playing metadata synced: {track.Title}");
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Failed to sync now-playing metadata: {ex.Message}");
            }
        });
    }

    private void ApplySingleItemSource(PlayerSource source, float startVolume = 1f)
    {
        if (_player is null || string.IsNullOrEmpty(source.Url)) return;

        var rebuildNativeRadioPlaylist = _radioNativePlaylistEnabled
            && !string.IsNullOrEmpty(_audioPlayerService?.ActiveRadioTitle);

        _resolvedQueueMediaItems = null;
        _gaplessPrebufferedUrl = null;
        // Stop the current AudioTrack before replacing the item. On Bluetooth A2DP,
        // SetMediaItem alone can publish new MediaSession metadata while the old
        // decoder keeps pumping until the first song ends.
        _ignorePlayerEnded = true;
        EndNetworkRecovery();
        _player.Stop();
        _player.ClearMediaItems();
        _restoredPrepareInProgress = false;
        PreparePlayerWithSource(_player, source, startVolume <= 0 ? startVolume : startVolume * _loudnessLinearGain, playWhenReady: true);
        if (startVolume > 0)
            _player.Volume = startVolume * _loudnessLinearGain;
        Log.Info(Tag, $"Playing: {(_audioPlayerService?.CurrentTrack ?? _pendingTrack)?.Title ?? "unknown"}");

        // In-app / service skip collapses the native playlist. Rebuild remaining
        // radio items for Android Auto only when Media3 already owned that playlist.
        if (!rebuildNativeRadioPlaylist)
            return;

        ReconcileRadioNativePlaylist();
    }

    private void OnSourceChanged(PlayerSource source)
    {
        if (_syncingFromExoPlayer) return;
        if (_player is null || string.IsNullOrEmpty(source.Url)) return;

        UpdateAuthHeaders();

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                if (_crossfadeInProgress)
                    CancelCrossfadeForUserSkip();

                // Gapless: promote the prebuffered secondary in place (do not reload).
                if (_crossfadePlayer is not null
                    && string.Equals(_gaplessPrebufferedUrl, source.Url, StringComparison.Ordinal)
                    && _crossfadePlayer.PlaybackState is 2 or 3)
                {
                    var peak = _loudnessLinearGain;
                    _crossfadePlayer.Volume = peak;
                    _crossfadePlayer.PlayWhenReady = true;
                    _crossfadePlayer.Play();
                    PromoteIncomingInPlace();
                    return;
                }

                // In-app Next always hard-cuts. Seeking a native radio playlist here
                // updates MediaSession artwork while the old AudioTrack keeps playing.
                ApplySingleItemSource(source);
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"Failed to set media source: {ex}");
            }
        });
    }

    private void BindSessionToIncoming()
    {
        if (_forwardingPlayer is null || _crossfadePlayer is null)
            return;

        _forwardingPlayer.SetActivePlayer(_crossfadePlayer);
        _sessionOnIncoming = true;
        _forwardingPlayer.NotifyQueueChanged();
    }

    private void CancelCrossfadeForUserSkip()
    {
        _fadeCts?.Cancel();
        _crossfadeInProgress = false;
        if (_sessionOnIncoming)
            PromoteIncomingInPlace();
    }

    private void PromoteIncomingInPlace()
    {
        if (_player is null || _crossfadePlayer is null || _forwardingPlayer is null)
            return;

        var outgoing = _player;
        var incoming = _crossfadePlayer;

        outgoing.RemoveListener(this);
        incoming.AddListener(this);

        if (_audioAttributes is not null)
        {
            incoming.SetAudioAttributes(_audioAttributes, true);
            outgoing.SetAudioAttributes(_audioAttributes, false);
        }

        _player = incoming;
        _crossfadePlayer = outgoing;
        _forwardingPlayer.SetActivePlayer(incoming);
        _sessionOnIncoming = false;

        outgoing.Stop();
        outgoing.ClearMediaItems();
        outgoing.Volume = 0f;
        _gaplessPrebufferedUrl = null;

        if (incoming.AudioSessionId != AndroidX.Media3.Common.C.AudioSessionIdUnset)
            _audioEqualizer.Attach(incoming.AudioSessionId);

        if (_audioPlayerService is not null)
        {
            _updatingFromPlayer = true;
            _audioPlayerService.CurrentTime = Math.Max(0, incoming.CurrentPosition) / 1000.0;
            if (incoming.Duration > 0)
                _audioPlayerService.Duration = incoming.Duration / 1000.0;
            _audioPlayerService.PlaybackState = incoming.IsPlaying
                ? PlaybackState.Playing
                : PlaybackState.Paused;
            _updatingFromPlayer = false;
        }

        if (incoming.IsPlaying)
            StartPositionUpdates();

        Log.Info(Tag, "Promoted incoming player in place");
        _forwardingPlayer.NotifyQueueChanged();
        ApplyNowPlayingMetadata(incoming, _audioPlayerService?.CurrentTrack);
        ReconcileRadioNativePlaylist();

        // This player had no listener while it was prebuffering or blending.
        if (incoming.PlayerError is { } error)
        {
            LogPlayerError(error);
            HandlePlayerError(error);
        }
    }

    private void TransferPlaybackFocusToIncoming()
    {
        if (_audioAttributes is null || _crossfadePlayer is null)
            return;

        _crossfadePlayer.SetAudioAttributes(_audioAttributes, true);
        _player?.SetAudioAttributes(_audioAttributes, false);
    }

    private Task OnPlayRequested()
    {
        if (_updatingFromPlayer) return Task.CompletedTask;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (TryReloadCurrentTrackOnEmptyPlayer())
                return;

            TryPrepareAfterError();
            _player?.Play();
            if (_crossfadeInProgress)
                _crossfadePlayer?.Play();
        });
        return Task.CompletedTask;
    }

    /// <summary>
    /// The queue has a current track but this player has nothing loaded (service recreated
    /// under a live queue): reload the track at its position instead of a silent no-op.
    /// </summary>
    private bool TryReloadCurrentTrackOnEmptyPlayer()
    {
        if (_isVideoMode || _player is null || _player.MediaItemCount > 0)
            return false;
        if (_audioPlayerService is not { CurrentTrack: not null } audio || audio.IsAwaitingRestoredPlay)
            return false;

        Log.Info(Tag, "Play requested on an empty player, reloading the current track");
        audio.HoldResumePosition();
        _ = audio.RecoverAfterNativePlaybackFailureAsync();
        return true;
    }

    private Task OnPauseRequested()
    {
        if (_updatingFromPlayer) return Task.CompletedTask;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _player?.Pause();
            if (_crossfadeInProgress)
                _crossfadePlayer?.Pause();
        });
        return Task.CompletedTask;
    }

    private Task OnStopRequested()
    {
        if (_updatingFromPlayer) return Task.CompletedTask;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            EndNetworkRecovery();
            _player?.Stop();
            _crossfadePlayer?.Stop();
        });
        return Task.CompletedTask;
    }

    private Task OnSeekRequested(double positionSeconds)
    {
        if (_updatingFromPlayer) return Task.CompletedTask;
        MainThread.BeginInvokeOnMainThread(() =>
            _player?.SeekTo((long)(positionSeconds * 1000)));
        return Task.CompletedTask;
    }

    private AudioQueueItem? _pendingTrack;

    private void OnCurrentTrackChanged(AudioQueueItem? track)
    {
        _pendingTrack = track;
        RefreshLoudnessGain(applyToPlayer: !_crossfadeInProgress);
        // Crossfade defers this event until after promote; push metadata so
        // Android Auto / notification never stay one track behind. Skip this
        // during a hard cut: ReplaceMediaItem on the old URI is the Bluetooth
        // "title changed, audio did not" bug.
        if (!_crossfadeInProgress && !_syncingFromExoPlayer && !_ignorePlayerEnded)
            SyncNowPlayingMetadata(track);
        // Radio resolve fills the in-memory queue before Media3 has items.
        // InvalidateState in that window crashed with an empty timeline.
        if (!_syncingFromExoPlayer)
            _forwardingPlayer?.NotifyQueueChanged();
        RefreshCustomActions();
    }

    private void OnActiveRadioChanged()
    {
        if (_audioPlayerService?.ActiveRadioTitle is not null)
            return;

        _radioNativePlaylistEnabled = false;
        _radioAwaitingMedia3Playlist = false;
        _radioMediaIdsOnPlayer.Clear();
        _syncingFromExoPlayer = false;
        CancelRadioPlaylistSyncDebounce();
        CancelRadioPlaylistFill();
    }

    private void OnQueueChanged()
    {
        if (!_radioNativePlaylistEnabled)
            return;
        if (string.IsNullOrEmpty(_audioPlayerService?.ActiveRadioTitle))
            return;
        if (_radioAwaitingMedia3Playlist)
            return;

        ScheduleRadioPlaylistSync();
        StartRadioPlaylistFill();
    }

    private void TryCompleteRadioPlaylistHandoff(bool requireItems = true)
    {
        if (!_radioAwaitingMedia3Playlist)
            return;
        if (requireItems && (_player is null || _player.MediaItemCount == 0))
            return;

        _radioAwaitingMedia3Playlist = false;
        _syncingFromExoPlayer = false;
        ReconcileRadioNativePlaylist();
        StartRadioPlaylistFill();
    }

    private void ScheduleRadioPlaylistHandoffTimeout()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (!_radioAwaitingMedia3Playlist)
                return;

            Log.Warn(Tag, "Radio playlist handoff timed out; enabling refill sync");
            // ExoPlayer must only be touched on the main looper.
            await MainThread.InvokeOnMainThreadAsync(() => TryCompleteRadioPlaylistHandoff(requireItems: false));
        });
    }

    private void SyncQueueIndexFromPlayer(MediaItem? mediaItem)
    {
        if (_audioPlayerService is null)
            return;

        var queue = _audioPlayerService.Queue;
        var index = -1;

        if (mediaItem?.MediaId is not null && Guid.TryParse(mediaItem.MediaId, out var mediaId))
        {
            for (var i = 0; i < queue.Count; i++)
            {
                if (queue[i].MediaId == mediaId)
                {
                    index = i;
                    break;
                }
            }
        }

        if (index < 0 && _player is not null)
            index = _player.CurrentMediaItemIndex;

        if (index >= 0)
            _audioPlayerService.SyncCurrentIndexFromExternalPlayer(index);

        _forwardingPlayer?.NotifyQueueChanged();
    }

    private void ReconcileRadioNativePlaylist()
    {
        if (_audioPlayerService is null || _player is null)
            return;
        if (!_radioNativePlaylistEnabled)
            return;
        if (string.IsNullOrEmpty(_audioPlayerService.ActiveRadioTitle))
            return;
        if (_radioAwaitingMedia3Playlist)
            return;

        SnapshotRadioMediaIdsFromPlayer();
        ScheduleRadioPlaylistSync();
    }

    private void SnapshotRadioMediaIdsFromPlayer()
    {
        _radioMediaIdsOnPlayer.Clear();
        if (_player is null)
            return;

        var count = _player.MediaItemCount;
        var ids = new string?[count];
        for (var i = 0; i < count; i++)
            ids[i] = _player.GetMediaItemAt(i)?.MediaId;

        foreach (var id in AndroidAutoRadioPlaylist.ParsePlayerMediaIds(ids))
            _radioMediaIdsOnPlayer.Add(id);

        if (count > 0
            && _radioMediaIdsOnPlayer.Count == 0
            && _audioPlayerService?.CurrentPlayingTrack is { } current)
            _radioMediaIdsOnPlayer.Add(current.MediaId);
    }

    private void StartRadioPlaylistFill()
    {
        if (!_radioNativePlaylistEnabled)
            return;
        if (string.IsNullOrEmpty(_audioPlayerService?.ActiveRadioTitle))
            return;

        CancelRadioPlaylistFill();
        var cts = new CancellationTokenSource();
        _radioFillCts = cts;
        _ = FillAndroidAutoRadioPlaylistAsync(cts.Token);
    }

    private void CancelRadioPlaylistFill()
    {
        _radioFillCts?.Cancel();
        _radioFillCts?.Dispose();
        _radioFillCts = null;
    }

    private async Task FillAndroidAutoRadioPlaylistAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < RadioFillMaxAttempts; attempt++)
        {
            try
            {
                await Task.Delay(RadioFillRetry, cancellationToken);
            }
            catch (System.OperationCanceledException)
            {
                return;
            }

            if (!_radioNativePlaylistEnabled
                || string.IsNullOrEmpty(_audioPlayerService?.ActiveRadioTitle))
                return;

            if (_radioAwaitingMedia3Playlist)
            {
                await MainThread.InvokeOnMainThreadAsync(() => TryCompleteRadioPlaylistHandoff());
                continue;
            }

            await SyncRadioPlaylistToPlayerAsync();

            var stillMissing = 0;
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                SnapshotRadioMediaIdsFromPlayer();
                stillMissing = AndroidAutoRadioPlaylist.MissingFromPlayer(
                    _audioPlayerService!.Queue,
                    _audioPlayerService.CurrentIndex,
                    _radioMediaIdsOnPlayer).Count;
            });

            if (stillMissing == 0)
                return;
        }

        Log.Warn(Tag, "Radio playlist fill stopped with tracks still missing from the player");
    }

    private void ScheduleRadioPlaylistSync()
    {
        CancelRadioPlaylistSyncDebounce();
        var cts = new CancellationTokenSource();
        _radioSyncDebounceCts = cts;
        _ = DebouncedRadioPlaylistSyncAsync(cts.Token);
    }

    private void CancelRadioPlaylistSyncDebounce()
    {
        _radioSyncDebounceCts?.Cancel();
        _radioSyncDebounceCts?.Dispose();
        _radioSyncDebounceCts = null;
    }

    private async Task DebouncedRadioPlaylistSyncAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(RadioPlaylistSyncDebounce, cancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return;
        }

        await SyncRadioPlaylistToPlayerAsync();
    }

    private async Task SyncRadioPlaylistToPlayerAsync()
    {
        if (_audioPlayerService is null || _player is null)
            return;
        if (string.IsNullOrEmpty(_audioPlayerService.ActiveRadioTitle))
            return;
        if (_radioAwaitingMedia3Playlist)
            return;

        try
        {
            await _radioPlaylistSync.WaitAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            while (true)
            {
                if (string.IsNullOrEmpty(_audioPlayerService.ActiveRadioTitle))
                    return;

                AndroidAutoRadioPlaylist.Gap gap = new([], []);
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    SnapshotRadioMediaIdsFromPlayer();
                    gap = AndroidAutoRadioPlaylist.MissingFromPlayer(
                        _audioPlayerService.Queue,
                        _audioPlayerService.CurrentIndex,
                        _radioMediaIdsOnPlayer);
                });
                if (gap.Count == 0)
                    return;

                var toPrepend = await CreatePlayerMediaItemsAsync(gap.ToPrepend);
                var toAppend = await CreatePlayerMediaItemsAsync(gap.ToAppend);
                if (toPrepend.Count == 0 && toAppend.Count == 0)
                    return;

                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    if (_player is null)
                        return;

                    _radioAppending = true;
                    try
                    {
                        if (toPrepend.Count > 0)
                            AddRadioMediaItems(0, toPrepend);
                        if (toAppend.Count > 0)
                            AddRadioMediaItems(toAppend);

                        SnapshotRadioMediaIdsFromPlayer();
                        _forwardingPlayer?.NotifyQueueChanged();
                        Log.Info(Tag, $"Radio playlist prepended {toPrepend.Count} and appended {toAppend.Count} track(s), player now has {_player.MediaItemCount}");
                    }
                    finally
                    {
                        _radioAppending = false;
                    }
                });
            }
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Radio playlist sync failed: {ex.Message}");
        }
        finally
        {
            try
            {
                _radioPlaylistSync.Release();
            }
            catch (ObjectDisposedException)
            {
                // Service is tearing down.
            }
        }
    }

    private async Task<List<MediaItem>> CreatePlayerMediaItemsAsync(IReadOnlyList<AudioQueueItem> tracks)
    {
        var items = new List<MediaItem>();
        foreach (var track in tracks)
        {
            var item = await TryCreatePlayerMediaItemAsync(track);
            if (item is not null)
                items.Add(item);
        }

        return items;
    }

    private void AddRadioMediaItems(List<MediaItem> items)
    {
        if (_forwardingPlayer is not null)
            _forwardingPlayer.AddMediaItems(items);
        else
            _player?.AddMediaItems(items);

        RememberResolvedRadioItems(items);
    }

    private void AddRadioMediaItems(int index, List<MediaItem> items)
    {
        if (_forwardingPlayer is not null)
            _forwardingPlayer.AddMediaItems(index, items);
        else
            _player?.AddMediaItems(index, items);

        RememberResolvedRadioItems(items);
    }

    private void RememberResolvedRadioItems(List<MediaItem> items)
    {
        if (_resolvedQueueMediaItems is List<MediaItem> resolved)
            resolved.AddRange(items);
        else
            _resolvedQueueMediaItems = [.. items];
    }

    private bool _acceptEncodingConfigured;
    private volatile string? _cachedAccessToken;

    private void EnsureServerBaseAddress()
    {
        var services = IPlatformApplication.Current?.Services;
        if (services is null)
            return;

        // Not ApplyServerUrl: resolving K7ServerManagerService / OpenIddict here blocked the
        // main thread for 24 s on a 32-bit TV box (ANR "executing service").
        if (MauiSessionBootstrap.ApplyHttpBaseAddress(services) && _k7ServerService?.HttpClient.BaseAddress is not null)
            Log.Info(Tag, $"BaseAddress set to {_k7ServerService.HttpClient.BaseAddress}");
    }

    private void SubscribeToAuthEvents(IServiceProvider services)
    {
        if (_authEvents is not null)
            return;

        _authEvents = services.GetService<ICustomAuthenticationStateProvider>();
        if (_authEvents is not null)
            _authEvents.AccessTokenChanged += OnAccessTokenChanged;
    }

    private void UnsubscribeFromAuthEvents()
    {
        if (_authEvents is null)
            return;

        _authEvents.AccessTokenChanged -= OnAccessTokenChanged;
        _authEvents = null;
    }

    private void OnAccessTokenChanged(object? sender, EventArgs e)
    {
        _cachedAccessToken = null;
        if (!MainThread.IsMainThread)
        {
            UpdateAuthHeaders();
            return;
        }

        // The re-read is a synchronous SecureStorage round trip (~300 ms on a TV box): never
        // on the main thread. A refresh raised from the Blazor dispatcher lands here.
        _ = Task.Run(() =>
        {
            try
            {
                UpdateAuthHeaders();
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Auth header refresh failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Picks up the queue the shared player already holds: a persisted session restored before
    /// this service existed, or the live queue of a previous service instance that Android
    /// stopped. Without it the new ExoPlayer stays empty and Play does nothing.
    /// </summary>
    private async Task AdoptExistingSessionAsync()
    {
        try
        {
            await _headlessReady;
            if (_audioPlayerService is not { } audio)
                return;

            var reload = false;
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (_player is null || _player.MediaItemCount > 0)
                    return;
                if (audio.IsAwaitingRestoredPlay || audio.CurrentTrack is null)
                    return;

                // Live queue without a prepared player. A load that started before this
                // service existed is replayed. A paused track is re-armed at its position.
                if (audio.PlaybackState is PlaybackState.Buffering or PlaybackState.Playing)
                    reload = true;
                else
                    audio.HoldResumePosition();
            });

            if (reload)
            {
                await MainThread.InvokeOnMainThreadAsync(() => audio.RecoverAfterNativePlaybackFailureAsync());
                return;
            }

            if (!audio.IsAwaitingRestoredPlay)
                return;

            var source = await audio.ResolveRestoredSourceAsync();
            if (source is null || string.IsNullOrEmpty(source.Url) || !audio.IsAwaitingRestoredPlay)
                return;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (_player is null || _player.MediaItemCount > 0)
                        return;
                    if (_audioPlayerService is not { IsAwaitingRestoredPlay: true })
                        return;

                    // Buffering while a restore is armed: Play was pressed before this
                    // service started, so start the track instead of leaving it paused.
                    var playNow = _audioPlayerService.PlaybackState == PlaybackState.Buffering;
                    RefreshLoudnessGain(applyToPlayer: false);
                    _restoredPrepareInProgress = !playNow;
                    PreparePlayerWithSource(_player, source, _loudnessLinearGain, playWhenReady: playNow);
                    _audioPlayerService.CompleteRestoredPrepare();
                    _forwardingPlayer?.NotifyQueueChanged();
                    Log.Info(Tag, $"Adopted session ({(playNow ? "playing" : "paused")}): {_audioPlayerService.CurrentTrack?.Title ?? "unknown"}");
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Session adoption failed: {ex.Message}");
                }
            });
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Session adoption failed: {ex.Message}");
        }
    }

    private static void FlushMusicSession()
    {
        var persistence = IPlatformApplication.Current?.Services
            .GetService<MusicSessionPersistenceService>();
        if (persistence is null)
            return;

        try
        {
            Task.Run(() => persistence.FlushAsync()).Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Music session flush failed: {ex.Message}");
        }
    }

    private async Task PrepareHeadlessSessionAsync()
    {
        var services = IPlatformApplication.Current?.Services;
        if (services is null)
            return;

        try
        {
            // Thread pool: started from OnCreate, the chain (refresh grant, device init, music
            // session, their HTTP / JSON) otherwise continues on the main-thread context and
            // JITs there (2.4 s stall on a 32-bit TV box).
            await Task.Run(async () =>
            {
                await MauiSessionBootstrap.EnsureReadyAsync(services);
                // The restore can adopt a stored session without raising AccessTokenChanged:
                // drop the token read at OnCreate, off the main thread.
                _cachedAccessToken = null;
                UpdateAuthHeaders();
            });
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Headless session restore failed: {ex}");
        }
    }

    private async Task EnsureHeadlessSessionAsync()
    {
        TryInitializeService();
        await _headlessReady;
        UpdateAuthHeaders();
    }

    private bool TryRecoverUnauthorizedPlayback(PlaybackException? error)
    {
        if (!IsUnauthorizedPlaybackError(error))
            return false;
        if (_streamAuthRecoveryCount >= MaxStreamAuthRecoveries)
            return false;

        _streamAuthRecoveryCount++;
        Log.Warn(Tag, $"Unauthorized stream (attempt {_streamAuthRecoveryCount}), refreshing session");

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await EnsureHeadlessSessionAsync();
                if (_authEvents is not null)
                    await _authEvents.TryRefreshAsync(forceRefresh: true);
                UpdateAuthHeaders();

                if (_player is null)
                    return;

                _player.Prepare();
                _player.PlayWhenReady = true;
                _player.Play();
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"Stream auth recovery failed: {ex.Message}");
            }
        });
        return true;
    }

    private static bool IsUnauthorizedPlaybackError(PlaybackException? error)
    {
        if (error is null)
            return false;

        if (error.ErrorCode == ExoErrorCodeIoBadHttpStatus)
            return true;

        Java.Lang.Throwable? cause = error.Cause;
        var depth = 0;
        while (cause is not null && depth < 8)
        {
            if (cause is HttpDataSourceInvalidResponseCodeException invalid
                && invalid.ResponseCode is 401 or 403)
                return true;

            cause = cause.Cause;
            depth++;
        }

        return false;
    }

    private void UpdateAuthHeaders()
    {
        if (_httpDataSourceFactory is null) return;

        EnsureServerBaseAddress();

        // Android Auto service sometimes runs without compression assemblies loaded;
        // ask for identity encoding to avoid gzip/deflate decompression path.
        // Configure once - mutating DefaultRequestHeaders while requests are in
        // flight throws InvalidOperationException. Do this even without a token so
        // unauthenticated/probe requests still decode.
        if (_k7ServerService is not null && !_acceptEncodingConfigured)
        {
            try
            {
                _k7ServerService.HttpClient.DefaultRequestHeaders.AcceptEncoding.Clear();
                _k7ServerService.HttpClient.DefaultRequestHeaders.AcceptEncoding.Add(
                    new StringWithQualityHeaderValue("identity"));
                _acceptEncodingConfigured = true;
            }
            catch (InvalidOperationException ex)
            {
                Log.Warn(Tag, $"Could not set Accept-Encoding: {ex.Message}");
            }
        }

        // Read token directly from device storage (DelegatingHandler adds it per-request to HttpClient,
        // but ExoPlayer's HttpDataSource needs it set explicitly). Cached: the read is a synchronous
        // SecureStorage round trip (hundreds of ms on a TV box) and the launcher's Media3 browse
        // callbacks reach this on the main thread every couple of seconds. OnAccessTokenChanged
        // drops the cache.
        var token = _cachedAccessToken;
        if (token is null)
        {
            var services = IPlatformApplication.Current?.Services;
            var deviceStorage = services?.GetService<IDeviceStorageService>();
            token = deviceStorage?.Get(K7.Shared.PreferenceKeys.ACCESS_TOKEN);
            // Never cache "no token": a read that lands before the session restore would
            // leave ExoPlayer without a Bearer until the next token rotation.
            if (!string.IsNullOrEmpty(token))
                _cachedAccessToken = token;
            MauiStartupTrace.Mark("MediaLibrary-token-read");
        }

        if (!string.IsNullOrEmpty(token))
        {
            var headers = new Dictionary<string, string>
            {
                ["Authorization"] = $"Bearer {token}"
            };
            _httpDataSourceFactory.SetDefaultRequestProperties(headers);

            if (_k7ServerService is not null)
            {
                _k7ServerService.HttpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
            }
        }
    }

    private const string LocalFilesPrefix = "https://k7-local-files/";

    private void SetPlayerArtwork(MediaMetadata.Builder metadataBuilder, string coverUrl)
    {
        if (coverUrl.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            var filePath = coverUrl["file://".Length..];
            if (File.Exists(filePath))
            {
                try
                {
                    var bytes = File.ReadAllBytes(filePath);
                    metadataBuilder.SetArtworkData(bytes, Java.Lang.Integer.ValueOf((int)MediaMetadata.PictureTypeFrontCover));
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Failed to read artwork for player: {ex.Message}");
                }
            }
        }
        else if (coverUrl.StartsWith(LocalFilesPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var relativePath = coverUrl[LocalFilesPrefix.Length..];
            var localPath = Path.Combine(FileSystem.AppDataDirectory, "downloads", relativePath);
            if (File.Exists(localPath))
            {
                try
                {
                    var bytes = File.ReadAllBytes(localPath);
                    metadataBuilder.SetArtworkData(bytes, Java.Lang.Integer.ValueOf((int)MediaMetadata.PictureTypeFrontCover));
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Failed to read artwork for player: {ex.Message}");
                }
            }
        }
        else
        {
            var absoluteUri = _k7ServerService?.GetAbsoluteUri(coverUrl);
            if (absoluteUri is not null)
                metadataBuilder.SetArtworkUri(global::Android.Net.Uri.Parse(absoluteUri.AbsoluteUri));
        }
    }

    // --- Position tracking ---

    private System.Timers.Timer? _positionTimer;

    private void StartPositionUpdates()
    {
        if (_positionTimer is not null) return;

        _positionTimer = new System.Timers.Timer(500);
        _positionTimer.Elapsed += (_, _) =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (_player is null || _audioPlayerService is null) return;

                    var position = _player.CurrentPosition / 1000.0;
                    var duration = _player.Duration / 1000.0;
                    var buffered = _player.BufferedPosition / 1000.0;

                    _updatingFromPlayer = true;
                    _audioPlayerService.CurrentTime = position;
                    if (duration > 0)
                        _audioPlayerService.Duration = duration;
                    if (buffered > 0)
                        _audioPlayerService.BufferedTime = buffered;
                    _updatingFromPlayer = false;
                }
                catch (Exception ex)
                {
                    Log.Error(Tag, $"Position update failed: {ex.Message}");
                }
            });
        };
        _positionTimer.Start();
    }

    private void StopPositionUpdates()
    {
        _positionTimer?.Stop();
        _positionTimer?.Dispose();
        _positionTimer = null;
    }

    public MediaSession.ConnectionResult? OnConnect(
        MediaSession? session,
        MediaSession.ControllerInfo? controller)
    {
        if (session is null)
            return null;

        var sessionCommands = new SessionCommands.Builder()!;
        var defaultCommands = MediaSession.ConnectionResult.DefaultSessionAndLibraryCommands?.Commands;
        if (defaultCommands is not null)
        {
            foreach (SessionCommand command in defaultCommands)
                sessionCommands.Add(command);
        }
        sessionCommands.Add(new SessionCommand(AndroidAutoPlaybackCommands.Shuffle, new Bundle())!);
        sessionCommands.Add(new SessionCommand(AndroidAutoPlaybackCommands.Repeat, new Bundle())!);
        sessionCommands.Add(new SessionCommand(AndroidAutoPlaybackCommands.Rate, new Bundle())!);

        var playerCommands = new PlayerCommands.Builder()!
            .AddAll(MediaSession.ConnectionResult.DefaultPlayerCommands)!
            .Add(AndroidAutoPlaybackCommands.CommandSetShuffleMode)!
            .Add(AndroidAutoPlaybackCommands.CommandSetRepeatMode)!
            .Build()!;

        var layout = BuildCustomLayout();
        return new MediaSession.ConnectionResult.AcceptedResultBuilder(session)!
            .SetAvailableSessionCommands(sessionCommands.Build()!)!
            .SetAvailablePlayerCommands(playerCommands)!
            .SetCustomLayout(layout)!
            .SetMediaButtonPreferences(layout)!
            .Build()!;
    }

    public IListenableFuture? OnCustomCommand(
        MediaSession? session,
        MediaSession.ControllerInfo? controller,
        SessionCommand? customCommand,
        Bundle? args)
    {
        var action = customCommand?.CustomAction;
        if (action == AndroidAutoPlaybackCommands.Shuffle)
            _audioPlayerService?.ToggleShuffle();
        else if (action == AndroidAutoPlaybackCommands.Repeat)
            _audioPlayerService?.CycleRepeatMode();
        else if (action == AndroidAutoPlaybackCommands.Rate)
            _ = CycleCurrentTrackRatingAsync();

        var future = ResolvableFuture.Create()!;
        future.Set(new SessionResult(SessionResult.ResultSuccess));
        return future;
    }

    private void RefreshCustomActions()
    {
        if (_session is null)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_session is null)
                return;

            var layout = BuildCustomLayout();
            _session.SetCustomLayout(layout);
            _session.SetMediaButtonPreferences(layout);
            _forwardingPlayer?.NotifyQueueChanged();
        });
    }

    private IList<CommandButton> BuildCustomLayout()
    {
        var shuffle = _audioPlayerService?.Shuffle == true;
        var repeat = _audioPlayerService?.Repeat ?? RepeatMode.Off;
        var track = _audioPlayerService?.CurrentPlayingTrack;
        var ratingValue = ResolveCurrentRating(track);
        var stars = AndroidAutoPlaybackCommands.ToStars(ratingValue);

        return
        [
            new CommandButton.Builder(shuffle ? CommandButton.IconShuffleOn : CommandButton.IconShuffleOff)!
                .SetDisplayName(T(shuffle ? "ShuffleOn" : "ShuffleOff"))!
                .SetSessionCommand(new SessionCommand(AndroidAutoPlaybackCommands.Shuffle, new Bundle()))!
                .SetSlots(CommandButton.SlotOverflow)!
                .Build()!,
            new CommandButton.Builder(RepeatIcon(repeat))!
                .SetDisplayName(T(RepeatName(repeat)))!
                .SetSessionCommand(new SessionCommand(AndroidAutoPlaybackCommands.Repeat, new Bundle()))!
                .SetSlots(CommandButton.SlotOverflow)!
                .Build()!,
            new CommandButton.Builder(stars > 0 ? CommandButton.IconStarFilled : CommandButton.IconStarUnfilled)!
                .SetCustomIconResId(RatingIcon(stars))!
                .SetDisplayName(string.Format(T("RateStars"), stars))!
                .SetSessionCommand(new SessionCommand(AndroidAutoPlaybackCommands.Rate, new Bundle()))!
                .SetEnabled(track is not null)!
                .SetSlots(CommandButton.SlotOverflow)!
                .Build()!
        ];
    }

    private static int RepeatIcon(RepeatMode repeat) => repeat switch
    {
        RepeatMode.One => CommandButton.IconRepeatOne,
        RepeatMode.All => CommandButton.IconRepeatAll,
        _ => CommandButton.IconRepeatOff
    };

    private static string RepeatName(RepeatMode repeat) => repeat switch
    {
        RepeatMode.One => "RepeatOne",
        RepeatMode.All => "RepeatAll",
        _ => "RepeatOff"
    };

    private int RatingIcon(int stars)
    {
        var name = stars is >= 1 and <= 5 ? $"ic_aa_stars_{stars}" : "ic_aa_stars_0";
        var id = Resources?.GetIdentifier(name, "drawable", PackageName) ?? 0;
        return id != 0 ? id : Resource.Drawable.ic_notification;
    }

    private int ResolveCurrentRating(AudioQueueItem? track)
    {
        if (track is null)
            return 0;

        if (_userRatings is not null && _userRatings.TryGet(track.MediaId, out var overlay))
            return overlay ?? 0;

        return track.UserRating ?? 0;
    }

    private async Task CycleCurrentTrackRatingAsync()
    {
        var track = _audioPlayerService?.CurrentPlayingTrack;
        if (track is null)
            return;

        var next = AndroidAutoPlaybackCommands.CycleValue(ResolveCurrentRating(track));
        var stored = next > 0 ? next : (int?)null;
        _userRatings?.Set(track.MediaId, stored);
        track.UserRating = stored;

        try
        {
            if (_connectivity?.IsOnline == true && _ratingService is not null)
                await _ratingService.RateMediaAsync(track.MediaId, next);
            else
                await JournalRatingAsync(track.MediaId, next);
        }
        catch (HttpRequestException)
        {
            await JournalRatingAsync(track.MediaId, next);
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Rating from Android Auto failed: {ex.Message}");
        }

        RefreshCustomActions();
    }

    private async Task JournalRatingAsync(Guid mediaId, int value)
    {
        var identityUserId = _localUsers?.GetLastActive()?.IdentityUserId;
        if (string.IsNullOrEmpty(identityUserId) || _playbackJournal is null)
            return;

        await _playbackJournal.RecordRatingAsync(mediaId, value, identityUserId);
    }

    private string T(string name) => _localizer is null ? name : _localizer[name];

    public IListenableFuture? OnGetLibraryRoot(
        MediaLibrarySession? session,
        MediaSession.ControllerInfo? browser,
        LibraryParams? libraryParams)
    {
        var root = new MediaItem.Builder()
            .SetMediaId(RootId)!
            .SetMediaMetadata(new MediaMetadata.Builder()
                .SetIsBrowsable(Java.Lang.Boolean.ValueOf(true))!
                .SetIsPlayable(Java.Lang.Boolean.ValueOf(false))!
                .SetMediaType(Java.Lang.Integer.ValueOf((int)MediaMetadata.MediaTypeFolderMixed))!
                .SetTitle("K7")!
                .Build()!)!
            .Build();

        var future = ResolvableFuture.Create()!;
        future.Set(LibraryResult.OfItem(root, libraryParams));
        return future;
    }

    public IListenableFuture? OnGetChildren(
        MediaLibrarySession? session,
        MediaSession.ControllerInfo? browser,
        string? parentId,
        int page,
        int pageSize,
        LibraryParams? libraryParams)
    {
        return BuildFuture(async () =>
        {
            IReadOnlyList<MediaBrowseItem> items;

            try
            {
                await EnsureHeadlessSessionAsync();

                if (parentId == RootId)
                    items = await _mediaBrowseService!.GetRootItemsAsync();
                else
                    items = await _mediaBrowseService!.GetChildrenAsync(parentId!);

                Log.Info(Tag, $"OnGetChildren({parentId}): returned {items.Count} items");
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Failed to load children for {parentId}: {ex}");
                items =
                [
                    new MediaBrowseItem
                    {
                        Id = "error:load-failed",
                        Title = T("UnableToLoad"),
                        Subtitle = T("CheckServerOrDownloads"),
                        IsBrowsable = false,
                        IsPlayable = false
                    }
                ];
            }

            var mediaItems = new List<MediaItem>(items.Count);
            foreach (var browseItem in items)
                mediaItems.Add(await ToMediaItemAsync(browseItem));

            // Grant URI permissions for content:// artwork URIs to the browsing controller
            if (browser?.PackageName is not null)
            {
                foreach (var mi in mediaItems)
                {
                    var artUri = mi.MediaMetadata?.ArtworkUri;
                    if (artUri is not null && artUri.Scheme == "content")
                    {
                        try
                        {
                            GrantUriPermission(browser.PackageName, artUri,
                                global::Android.Content.ActivityFlags.GrantReadUriPermission);
                            Log.Info(Tag, $"Granted URI permission to {browser.PackageName} for {artUri}");
                        }
                        catch (Exception ex)
                        {
                            Log.Warn(Tag, $"Failed to grant URI permission to {browser.PackageName}: {ex.Message}");
                        }
                    }
                }
            }
            else
            {
                Log.Warn(Tag, "Browser package is null, cannot grant URI permissions");
            }

            return LibraryResult.OfItemList(mediaItems, libraryParams)!;
        });
    }

    public IListenableFuture? OnSearch(
        MediaLibrarySession? session,
        MediaSession.ControllerInfo? browser,
        string? query,
        LibraryParams? libraryParams)
    {
        var future = ResolvableFuture.Create()!;
        future.Set(LibraryResult.OfVoid());
        // Notify that search results are available
        _ = Task.Run(async () =>
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(query) && browser is not null)
                {
                    var items = await _mediaBrowseService!.SearchAsync(query);
                    Log.Info(Tag, $"OnSearch({query}): found {items.Count} items");
                    session?.NotifySearchResultChanged(browser, query, items.Count, libraryParams);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Search notification failed: {ex.Message}");
            }
        });
        return future;
    }

    public IListenableFuture? OnGetSearchResult(
        MediaLibrarySession? session,
        MediaSession.ControllerInfo? browser,
        string? query,
        int page,
        int pageSize,
        LibraryParams? libraryParams)
    {
        return BuildFuture(async () =>
        {
            if (string.IsNullOrWhiteSpace(query))
                return LibraryResult.OfItemList(new List<MediaItem>(), libraryParams)!;

            try
            {
                var items = await _mediaBrowseService!.SearchAsync(query);
                Log.Info(Tag, $"OnGetSearchResult({query}): returned {items.Count} items");
                var mediaItems = new List<MediaItem>(items.Count);
                foreach (var browseItem in items)
                    mediaItems.Add(await ToMediaItemAsync(browseItem));
                return LibraryResult.OfItemList(mediaItems, libraryParams)!;
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Search failed for '{query}': {ex.Message}");
                return LibraryResult.OfItemList(new List<MediaItem>(), libraryParams)!;
            }
        });
    }

    public IListenableFuture? OnGetItem(
        MediaLibrarySession? session,
        MediaSession.ControllerInfo? browser,
        string? mediaId)
    {
        var id = mediaId ?? string.Empty;
        var (isBrowsable, isPlayable) = GetItemFlags(id);

        var item = new MediaItem.Builder()
            .SetMediaId(id)!
            .SetMediaMetadata(new MediaMetadata.Builder()
                .SetIsBrowsable(Java.Lang.Boolean.ValueOf(isBrowsable))!
                .SetIsPlayable(Java.Lang.Boolean.ValueOf(isPlayable))!
                .Build()!)!
            .Build();

        var future = ResolvableFuture.Create()!;
        future.Set(LibraryResult.OfItem(item, null));
        return future;
    }

    private static (bool IsBrowsable, bool IsPlayable) GetItemFlags(string mediaId)
    {
        if (mediaId.StartsWith("root:"))
            return (true, false);

        if (mediaId.StartsWith("home:section:", StringComparison.Ordinal)
            || mediaId.StartsWith("home-", StringComparison.Ordinal))
            return (true, false);

        // Any other home:* IDs are non-actionable placeholders.
        if (mediaId.StartsWith("home:", StringComparison.Ordinal))
            return (false, false);

        if (string.IsNullOrWhiteSpace(mediaId))
            return (false, false);

        if (mediaId.StartsWith("albums-letter:") || mediaId.StartsWith("artists-letter:"))
            return (true, false);

        if (mediaId.StartsWith("artist:"))
        {
            // "artist:guid:shuffle" = playable, "artist:guid" = browsable
            return mediaId.EndsWith(":shuffle") ? (false, true) : (true, false);
        }

        if (mediaId.StartsWith("album:"))
        {
            // "album:guid" = browsable album, "album:guid:shuffle" = playable shuffle, "album:guid:trackId" = playable track
            var afterPrefix = mediaId.AsSpan("album:".Length);
            return afterPrefix.Contains(':') ? (false, true) : (true, true);
        }

        if (mediaId.StartsWith("playlist:"))
        {
            var afterPrefix = mediaId.AsSpan("playlist:".Length);
            return afterPrefix.Contains(':') ? (false, true) : (true, true);
        }

        if (mediaId.StartsWith("radio:"))
            return (false, true);

        if (mediaId.StartsWith("download-group:"))
        {
            var afterPrefix = mediaId.AsSpan("download-group:".Length);
            return afterPrefix.Contains(':') ? (false, true) : (true, true);
        }

        return (false, true);
    }

    public IListenableFuture? OnAddMediaItems(
        MediaSession? session,
        MediaSession.ControllerInfo? controller,
        IList<MediaItem>? mediaItems)
    {
        if (mediaItems is null || mediaItems.Count == 0)
        {
            Log.Warn(Tag, "OnAddMediaItems: empty input");
            var empty = ResolvableFuture.Create()!;
            empty.Set(new Java.Util.ArrayList());
            return empty;
        }

        Log.Info(Tag, $"OnAddMediaItems: resolving {mediaItems.Count} item(s), mediaId={mediaItems[0]?.MediaId}");

        return BuildFuture(async () =>
        {
            var resolvedItems = new Java.Util.ArrayList();

            try
            {
                await EnsureHeadlessSessionAsync();
                UpdateAuthHeaders();

                foreach (var item in mediaItems)
                {
                    var mediaId = item.MediaId;
                    if (string.IsNullOrEmpty(mediaId)) continue;

                    var isRadio = mediaId.StartsWith("radio:", StringComparison.Ordinal);

                    // Block OnSourceChanged while resolving so Media3 owns the first SetMediaItem.
                    _syncingFromExoPlayer = true;
                    // A radio starts the shared queue itself (PlayRadioAsync): that raises
                    // IAudioPlayerService events the Blazor UI listens to, so run it on the
                    // main thread like PlayTracksAsync below, not on this worker.
                    var queueItems = isRadio
                        ? await MainThread.InvokeOnMainThreadAsync(async () =>
                        {
                            var started = await _mediaBrowseService!.GetPlayableItemsAsync(mediaId);
                            return _audioPlayerService is { Queue.Count: > 0 }
                                ? (IReadOnlyList<AudioQueueItem>)_audioPlayerService.Queue.ToArray()
                                : started;
                        })
                        : await _mediaBrowseService!.GetPlayableItemsAsync(mediaId);

                    Log.Info(Tag, $"OnAddMediaItems: GetPlayableItemsAsync({mediaId}) returned {queueItems.Count} tracks");

                    if (queueItems.Count > 0)
                    {
                        var failCount = 0;
                        var resolvedList = new List<MediaItem>();
                        var resolvedIds = new HashSet<Guid>();

                        async Task ResolveTracksAsync(
                            IReadOnlyList<AudioQueueItem> tracks,
                            bool firstOnly = false,
                            CancellationToken cancellationToken = default)
                        {
                            foreach (var track in tracks)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (!resolvedIds.Add(track.MediaId))
                                    continue;

                                var resolved = await TryCreatePlayerMediaItemAsync(track);
                                if (cancellationToken.IsCancellationRequested)
                                    return;

                                if (resolved is null)
                                {
                                    resolvedIds.Remove(track.MediaId);
                                    failCount++;
                                    continue;
                                }

                                resolvedList.Add(resolved);
                                resolvedItems.Add(resolved);
                                if (firstOnly)
                                    return;
                            }
                        }

                        // Radio: hand Media3 the first playable URI as soon as it exists.
                        // Remaining queue rows append after the player is ready. Waiting on
                        // the whole first batch made Android Auto time out on "your selection".
                        await ResolveTracksAsync(queueItems, firstOnly: isRadio);
                        if (isRadio && resolvedList.Count > 0)
                        {
                            using var extraCts = new CancellationTokenSource(RadioExtraUriBudget);
                            try
                            {
                                await ResolveTracksAsync(queueItems, firstOnly: false, extraCts.Token);
                            }
                            catch (System.OperationCanceledException)
                            {
                                Log.Info(Tag, "Radio extra URIs hit budget, returning what is ready");
                            }
                        }

                        if (isRadio && resolvedList.Count == 0 && _audioPlayerService is { Queue.Count: > 0 })
                            await ResolveTracksAsync(_audioPlayerService.Queue.ToArray(), firstOnly: true);

                        if (resolvedList.Count == 0 && queueItems.Count > 0)
                        {
                            Log.Warn(Tag, "OnAddMediaItems: no stream URLs, retrying after another session restore");
                            await EnsureHeadlessSessionAsync();
                            UpdateAuthHeaders();
                            resolvedIds.Clear();
                            await ResolveTracksAsync(queueItems, firstOnly: isRadio);
                            if (isRadio && resolvedList.Count == 0 && _audioPlayerService is { Queue.Count: > 0 })
                                await ResolveTracksAsync(_audioPlayerService.Queue.ToArray(), firstOnly: true);
                        }

                        if (failCount > 0)
                            Log.Warn(Tag, $"OnAddMediaItems: {failCount} tracks failed to get stream URL");

                        _resolvedQueueMediaItems = resolvedList;

                        if (isRadio)
                        {
                            _radioNativePlaylistEnabled = true;
                            _radioMediaIdsOnPlayer.Clear();
                            foreach (var id in resolvedIds)
                                _radioMediaIdsOnPlayer.Add(id);
                            _radioAwaitingMedia3Playlist = true;
                            _pendingTrack = _audioPlayerService?.CurrentTrack ?? queueItems[0];
                            ScheduleRadioPlaylistHandoffTimeout();
                            StartRadioPlaylistFill();
                        }
                        else
                        {
                            _radioNativePlaylistEnabled = false;
                            _radioAwaitingMedia3Playlist = false;
                            _radioMediaIdsOnPlayer.Clear();
                            CancelRadioPlaylistFill();

                            try
                            {
                                await MainThread.InvokeOnMainThreadAsync(() => _audioPlayerService!.PlayTracksAsync(queueItems, 0));
                            }
                            finally
                            {
                                _syncingFromExoPlayer = false;
                            }
                        }

                        Log.Info(Tag, $"OnAddMediaItems: queue ready with {resolvedItems.Size()} items for: {mediaId}");
                    }
                    else
                    {
                        // Never hand Media3 an unresolved item (no URI) - ExoPlayer NPEs in
                        // DefaultMediaSourceFactory.createMediaSource when Uri is null.
                        _syncingFromExoPlayer = false;
                        Log.Warn(Tag, $"OnAddMediaItems: no playable tracks for {mediaId}");
                    }
                }
            }
            catch (Exception ex)
            {
                _syncingFromExoPlayer = false;
                Log.Error(Tag, $"OnAddMediaItems: exception: {ex}");
            }

            // Ensure auth headers are set before Media3 starts playback
            UpdateAuthHeaders();

            Log.Info(Tag, $"OnAddMediaItems: returning {resolvedItems.Size()} resolved items to Media3");
            return (Java.Lang.Object)resolvedItems;
        });
    }

    private async Task<MediaItem?> TryCreatePlayerMediaItemAsync(AudioQueueItem track)
    {
        var streamUrl = await GetStreamUrl(track);
        if (streamUrl is null)
            return null;

        return new MediaItem.Builder()
            .SetMediaId(track.MediaId.ToString())!
            .SetUri(streamUrl)!
            .SetCustomCacheKey(track.IndexedFileId.ToString())!
            .SetMediaMetadata(BuildTrackMetadata(track))!
            .Build()!;
    }

    private async Task<string?> GetStreamUrl(AudioQueueItem track)
    {
        try
        {
            if (!string.IsNullOrEmpty(track.LocalPath))
                return track.LocalPath.Contains("://") ? track.LocalPath : $"file://{track.LocalPath}";

            if (_streamUriService is null) return null;

            var streamSession = await _streamUriService.GetOrCreateSessionAsync(track.IndexedFileId);
            return streamSession.Source?.Uri.AbsoluteUri;
        }
        catch (Exception ex)
        {
            Log.Warn(Tag, $"Stream URL failed for {track.Title}: {ex.Message}");
            return null;
        }
    }

    private async Task<MediaItem> ToMediaItemAsync(MediaBrowseItem item)
    {
        var metadataBuilder = new MediaMetadata.Builder()
            .SetTitle(item.Title)!
            .SetIsBrowsable(Java.Lang.Boolean.ValueOf(item.IsBrowsable))!
            .SetIsPlayable(Java.Lang.Boolean.ValueOf(item.IsPlayable))!;

        if (item.Subtitle is not null)
            metadataBuilder.SetArtist(item.Subtitle);

        if (item.ArtworkUrl is not null)
        {
            if (item.ArtworkUrl.StartsWith("file://", StringComparison.Ordinal))
            {
                // For local files, embed bitmap data directly (Android Auto can't load content:// reliably)
                var filePath = item.ArtworkUrl["file://".Length..];
                if (File.Exists(filePath))
                {
                    try
                    {
                        var bytes = File.ReadAllBytes(filePath);
                        metadataBuilder.SetArtworkData(bytes, Java.Lang.Integer.ValueOf((int)MediaMetadata.PictureTypeFrontCover));
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"Failed to read artwork file: {ex.Message}");
                    }
                }
                else
                {
                    Log.Warn(Tag, $"Artwork file not found: {filePath}");
                }
            }
            else
            {
                var artworkSet = false;

                // Prefer embedding bytes fetched with authenticated HttpClient; Android Auto host cannot always fetch protected URLs.
                if (_k7ServerService is not null)
                {
                    try
                    {
                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        var artworkBytes = await _k7ServerService.HttpClient.GetByteArrayAsync(item.ArtworkUrl, cts.Token);
                        if (artworkBytes.Length > 0)
                        {
                            metadataBuilder.SetArtworkData(artworkBytes, Java.Lang.Integer.ValueOf((int)MediaMetadata.PictureTypeFrontCover));
                            artworkSet = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"Failed to download browse artwork: {ex.Message}");
                    }
                }

                if (!artworkSet)
                {
                    var artworkUri = ResolveArtworkUriForBrowse(item.ArtworkUrl);
                    if (artworkUri is not null)
                        metadataBuilder.SetArtworkUri(artworkUri);
                    else
                        Log.Warn(Tag, $"Artwork resolved to null for: {item.ArtworkUrl}");
                }
            }
        }

        if (item.IsBrowsable && !item.IsPlayable)
            metadataBuilder.SetMediaType(Java.Lang.Integer.ValueOf((int)MediaMetadata.MediaTypeFolderMixed));

        return new MediaItem.Builder()
            .SetMediaId(item.Id)!
            .SetMediaMetadata(metadataBuilder.Build()!)!
            .Build()!;
    }

    private static global::Android.Net.Uri? ResolveArtworkUriForBrowse(string artworkUrl)
    {
        if (artworkUrl.StartsWith("file://", StringComparison.Ordinal))
        {
            var filePath = artworkUrl["file://".Length..];
            var file = new Java.IO.File(filePath);
            if (!file.Exists())
            {
                Log.Warn(Tag, $"Artwork file not found: {filePath}");
                return null;
            }

            try
            {
                return AndroidX.Core.Content.FileProvider.GetUriForFile(
                    global::Android.App.Application.Context,
                    "com.k7.maui.fileprovider",
                    file);
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"FileProvider failed for {filePath}: {ex.Message}");
                return null;
            }
        }

        return global::Android.Net.Uri.Parse(artworkUrl);
    }

    private static IListenableFuture BuildFuture<T>(Func<Task<T>> asyncFunc)
        where T : Java.Lang.Object
    {
        var future = ResolvableFuture.Create()!;

        _ = Task.Run(async () =>
        {
            try
            {
                var result = await asyncFunc();
                future.Set(result);
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"Error in media library callback: {ex.Message}");
                future.SetException(new Java.Lang.RuntimeException(ex.Message));
            }
        });

        return future;
    }

    // --- Video mode: PlayerService events -> notification ---

    private void SubscribeToVideoPlayerEvents()
    {
        if (_playerService is null) return;

        _playerService.IsVisibleChanged += OnVideoVisibilityChanged;
        _playerService.PlaybackStateChanged += OnVideoPlaybackStateChanged;
        _playerService.SourceChanged += OnVideoSourceChanged;
    }

    private void UnsubscribeFromVideoPlayerEvents()
    {
        if (_playerService is null) return;

        _playerService.IsVisibleChanged -= OnVideoVisibilityChanged;
        _playerService.PlaybackStateChanged -= OnVideoPlaybackStateChanged;
        _playerService.SourceChanged -= OnVideoSourceChanged;
    }

    private void OnVideoVisibilityChanged()
    {
        if (_playerService is null || _session is null) return;

        if (_playerService.IsVisible)
        {
            EnterVideoMode();
        }
        else
        {
            ExitVideoMode();
        }
    }

    private void EnterVideoMode()
    {
        _isVideoMode = true;
        EndNetworkRecovery();
        _audioEqualizer.Detach();
        Log.Info(Tag, "Entering video mode - activating video session");

        var source = _playerService?.Source;
        _videoSessionPlayer?.Activate(source?.Title, source?.CoverUrl);

        if (_videoSession is not null && !_videoSessionAdded)
        {
            AddSession(_videoSession);
            _videoSessionAdded = true;
        }
    }

    private void ExitVideoMode()
    {
        if (!_isVideoMode) return;

        _isVideoMode = false;
        Log.Info(Tag, "Exiting video mode - removing video session");

        _videoSessionPlayer?.Deactivate();

        if (_videoSession is not null && _videoSessionAdded)
        {
            RemoveSession(_videoSession);
            _videoSessionAdded = false;
        }

        if (_player is not null && _player.AudioSessionId != AndroidX.Media3.Common.C.AudioSessionIdUnset)
            _audioEqualizer.Attach(_player.AudioSessionId);
    }

    private void OnVideoPlaybackStateChanged(PlaybackState state)
    {
        if (!_isVideoMode) return;

        if (state is PlaybackState.Ended or PlaybackState.Idle && _playerService?.IsVisible == false)
        {
            ExitVideoMode();
            return;
        }

        _videoSessionPlayer?.NotifyStateChanged();
    }

    private void OnVideoSourceChanged(PlayerSource source)
    {
        if (!_isVideoMode) return;

        _videoSessionPlayer?.UpdateMetadata(source.Title, source.CoverUrl);
    }
}
