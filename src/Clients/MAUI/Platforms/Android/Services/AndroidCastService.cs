#if ANDROID
using Android.Content;
using K7.Clients.MAUI.Platforms.Android;
using K7.Clients.Shared.Interfaces;
using Microsoft.Extensions.Logging;
using AndroidX.MediaRouter.Media;
using Android.Gms.Cast;
using Android.Gms.Cast.Framework;
using Android.Gms.Cast.Framework.Media;
using Android.Gms.Common.Apis;
using Android.Gms.Common.Images;
using Android.Runtime;

namespace K7.Clients.MAUI.Platforms.Android.Services;

/// <summary>
/// Google Cast SDK integration for Android.
/// Discovers Chromecast devices and manages casting sessions.
/// </summary>
internal sealed class AndroidCastService : ICastService, IDisposable
{
    private static readonly TimeSpan SessionStartTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MediaLoadTimeout = TimeSpan.FromSeconds(20);

    private readonly ILogger<AndroidCastService> _logger;
    private CastContext? _castContext;
    private SessionManager? _sessionManager;
    private CastSessionManagerListener? _sessionListener;
    private MediaRouter? _mediaRouter;
    private MediaRouteSelector? _mediaRouteSelector;
    private CastMediaRouterCallback? _routerCallback;
    private readonly List<CastDeviceInfo> _devices = [];
    private bool _isCasting;
    private bool _castContextInitialized;
    private TaskCompletionSource<bool>? _pendingSessionStart;
    private RemoteMediaClient? _progressClient;
    private CastProgressListener? _progressListener;
    // True while a media loads: the previous one reports IDLE, which is not the end of the cast.
    private bool _loadInProgress;

    public bool IsAvailable
    {
        get
        {
            EnsureCastContext();
            return _castContext is not null;
        }
    }

    public bool IsLocalNetworkDenied { get; private set; }

    public bool ListsDevices => true;

    public bool IsCasting => _isCasting;
    public IReadOnlyList<CastDeviceInfo> DiscoveredDevices => _devices;

    public event Action? StateChanged;
    public event Action<IReadOnlyList<CastDeviceInfo>>? DevicesDiscovered;
    public event Action<CastMediaStatus>? MediaStatusUpdated;

    public AndroidCastService(ILogger<AndroidCastService> logger)
    {
        _logger = logger;
        // Defer CastContext / MediaRouter JNI until first cast use so cold start
        // does not pay for Google Play Services Cast on every launch.
    }

    private void EnsureCastContext()
    {
        if (_castContextInitialized)
            return;

        _castContextInitialized = true;
        InitializeCastContext();
    }

    private void InitializeCastContext()
    {
        try
        {
            var context = Platform.CurrentActivity ?? Platform.AppContext;
            _castContext = CastContext.GetSharedInstance(context);

            var modifier = new CastOptions.Modifier.Builder()
                .SetReceiverApplicationId(CastMediaControlIntent.DefaultMediaReceiverApplicationId)
                .Build();
            _castContext.ApplyOptionsModifier(modifier);

            _sessionManager = _castContext.SessionManager;

            _sessionListener = new CastSessionManagerListener(this);
            _sessionManager.AddSessionManagerListener(_sessionListener);

            _mediaRouter = MediaRouter.GetInstance(context);
            _mediaRouteSelector = new MediaRouteSelector.Builder()
                .AddControlCategory(CastMediaControlIntent.CategoryForCast(CastMediaControlIntent.DefaultMediaReceiverApplicationId))
                .Build();

            _logger.LogInformation("Google Cast SDK initialized");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Google Cast SDK");
        }
    }

    public async Task StartDiscoveryAsync()
    {
        if (!await AndroidLocalNetworkPermission.EnsureAsync())
        {
            IsLocalNetworkDenied = true;
            _logger.LogWarning("Local network permission denied. Cast discovery skipped");
            StateChanged?.Invoke();
            DevicesDiscovered?.Invoke(_devices);
            return;
        }

        IsLocalNetworkDenied = false;
        EnsureCastContext();
        if (_mediaRouter is null || _mediaRouteSelector is null) return;

        if (_routerCallback is null)
        {
            _routerCallback = new CastMediaRouterCallback(this);
            _mediaRouter.AddCallback(_mediaRouteSelector, _routerCallback, MediaRouter.CallbackFlagPerformActiveScan);
            _logger.LogDebug("Started Cast device discovery");
        }

        // Receivers found by an earlier scan are already in the router.
        OnDevicesUpdated();
    }

    public Task StopDiscoveryAsync()
    {
        if (_mediaRouter is null || _routerCallback is null) return Task.CompletedTask;

        _mediaRouter.RemoveCallback(_routerCallback);
        _routerCallback = null;
        _logger.LogDebug("Stopped Cast device discovery");
        return Task.CompletedTask;
    }

    public async Task<bool> CastAsync(CastMediaRequest request)
    {
        EnsureCastContext();
        if (_sessionManager is null)
            return false;

        // MediaRouter and RemoteMediaClient must be driven from the main thread.
        return await MainThread.InvokeOnMainThreadAsync(() => ConnectAndLoadAsync(request));
    }

    private async Task<bool> ConnectAndLoadAsync(CastMediaRequest request)
    {
        var castSession = await ConnectAsync(request.DeviceId);
        var remoteMediaClient = castSession?.RemoteMediaClient;
        if (remoteMediaClient is null)
        {
            _logger.LogWarning("No Cast session for receiver {DeviceId}", request.DeviceId);
            return false;
        }

        var metadata = new MediaMetadata(MediaMetadata.MediaTypeMovie);
        if (!string.IsNullOrEmpty(request.Title))
        {
            metadata.PutString(MediaMetadata.KeyTitle, request.Title);
        }
        if (!string.IsNullOrEmpty(request.Subtitle))
        {
            metadata.PutString(MediaMetadata.KeySubtitle, request.Subtitle);
        }
        if (!string.IsNullOrEmpty(request.ThumbnailUrl))
        {
            metadata.AddImage(new WebImage(global::Android.Net.Uri.Parse(request.ThumbnailUrl)!));
        }

        var mediaInfoBuilder = new MediaInfo.Builder(request.StreamUrl)
            .SetStreamType(MediaInfo.StreamTypeBuffered)
            .SetContentType(request.ContentType)
            .SetMetadata(metadata);

        if (request.Duration.HasValue)
        {
            mediaInfoBuilder.SetStreamDuration((long)(request.Duration.Value * 1000));
        }

        if (request.TextTracks.Count > 0)
        {
            var tracks = request.TextTracks
                .Select(t => new MediaTrack.Builder(t.Id, MediaTrack.TypeText)
                    .SetName(t.Name)
                    .SetLanguage(t.Language)
                    .SetSubtype(MediaTrack.SubtypeSubtitles)
                    .SetContentId(t.Url)
                    .SetContentType("text/vtt")
                    .Build())
                .ToList();
            mediaInfoBuilder.SetMediaTracks(tracks);
        }

        if (request.TextStyle is { } style)
            mediaInfoBuilder.SetTextTrackStyle(ToTextTrackStyle(style));

        var loadOptions = new MediaLoadOptions.Builder()
            .SetAutoplay(true)
            .SetPlayPosition((long)(request.StartPosition * 1000))
            .Build();

        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _loadInProgress = true;
        bool success;
        try
        {
            var pendingResult = remoteMediaClient.Load(mediaInfoBuilder.Build(), loadOptions);
            pendingResult.SetResultCallback(new CastResultCallback(loaded));

            var finished = await Task.WhenAny(loaded.Task, Task.Delay(MediaLoadTimeout));
            success = finished == loaded.Task && loaded.Task.Result;
        }
        finally
        {
            _loadInProgress = false;
        }

        if (!success)
        {
            _logger.LogWarning("Cast receiver did not load {ContentType}", request.ContentType);
            return false;
        }

        FollowProgress(remoteMediaClient);
        _isCasting = true;
        StateChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Selecting the receiver's route makes the Cast framework open a session; wait for the
    /// session listener to report it. A null id keeps the session already open, if any.
    /// </summary>
    private async Task<CastSession?> ConnectAsync(string? deviceId)
    {
        var current = _sessionManager?.CurrentCastSession;
        if (deviceId is null || _mediaRouter is null)
            return current is { IsConnected: true } ? current : null;

        if (current is { IsConnected: true } && _mediaRouter.SelectedRoute.Id == deviceId)
            return current;

        var route = _mediaRouter.Routes.FirstOrDefault(r => r.Id == deviceId);
        if (route is null)
        {
            _logger.LogWarning("Cast receiver {DeviceId} is no longer on the network", deviceId);
            return null;
        }

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingSessionStart = started;
        _mediaRouter.SelectRoute(route);

        var finished = await Task.WhenAny(started.Task, Task.Delay(SessionStartTimeout));
        _pendingSessionStart = null;
        if (finished != started.Task || !started.Task.Result)
        {
            _logger.LogWarning("Cast session to {DeviceName} did not start", route.Name);
            return null;
        }

        return _sessionManager?.CurrentCastSession;
    }

    public Task StopCastingAsync()
    {
        var castSession = _sessionManager?.CurrentCastSession;
        castSession?.RemoteMediaClient?.Stop();
        _sessionManager?.EndCurrentSession(true);
        _isCasting = false;
        StateChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task SendTransportCommandAsync(CastTransportCommand command)
    {
        var remoteMediaClient = _sessionManager?.CurrentCastSession?.RemoteMediaClient;
        if (remoteMediaClient is null) return Task.CompletedTask;

        switch (command)
        {
            case CastTransportCommand.Play:
                remoteMediaClient.Play();
                break;
            case CastTransportCommand.Pause:
                remoteMediaClient.Pause();
                break;
            case CastTransportCommand.Stop:
                remoteMediaClient.Stop();
                _isCasting = false;
                StateChanged?.Invoke();
                break;
        }

        return Task.CompletedTask;
    }

    public Task SeekAsync(double positionSeconds) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            var remoteMediaClient = _sessionManager?.CurrentCastSession?.RemoteMediaClient;
            remoteMediaClient?.Seek(new MediaSeekOptions.Builder()
                .SetPosition((long)(positionSeconds * 1000))
                .Build());
        });

    public Task SetVolumeAsync(double volume) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            var castSession = _sessionManager?.CurrentCastSession;
            if (castSession is not null)
                castSession.Volume = Math.Clamp(volume, 0, 1);
        });

    public Task<bool> SetActiveTextTrackAsync(int? trackId) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var remoteMediaClient = _sessionManager?.CurrentCastSession?.RemoteMediaClient;
            if (remoteMediaClient is null)
                return false;

            long[] activeTracks = trackId is int id ? [id] : [];
            var applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            remoteMediaClient.SetActiveMediaTracks(activeTracks).SetResultCallback(new CastResultCallback(applied));

            var finished = await Task.WhenAny(applied.Task, Task.Delay(MediaLoadTimeout));
            if (finished == applied.Task && applied.Task.Result)
                return true;

            _logger.LogWarning("Cast receiver did not switch subtitles to {TrackId}", trackId);
            return false;
        });

    private static TextTrackStyle ToTextTrackStyle(CastTextStyle style) => new()
    {
        ForegroundColor = ToArgb(style.ForegroundColor),
        BackgroundColor = ToArgb(style.BackgroundColor),
        EdgeType = style.Edge == CastTextEdge.DropShadow ? TextTrackStyle.EdgeTypeDropShadow : TextTrackStyle.EdgeTypeNone,
        EdgeColor = ToArgb(style.EdgeColor),
        FontScale = (float)style.FontScale,
        FontGenericFamily = style.Font switch
        {
            CastTextFont.Serif => TextTrackStyle.FontFamilySerif,
            CastTextFont.Monospace => TextTrackStyle.FontFamilyMonospacedSansSerif,
            _ => TextTrackStyle.FontFamilySansSerif
        },
        WindowType = TextTrackStyle.WindowTypeNone
    };

    /// <summary>#RRGGBBAA (Cast) to the ARGB int Android uses.</summary>
    private static int ToArgb(string castColor)
    {
        var hex = castColor.TrimStart('#');
        var rgba = Convert.ToUInt32(hex, 16);
        return unchecked((int)((rgba >> 8) | (rgba << 24)));
    }

    /// <summary>Reports position and state every second, for the remote control.</summary>
    private void FollowProgress(RemoteMediaClient remoteMediaClient)
    {
        if (ReferenceEquals(_progressClient, remoteMediaClient))
            return;

        if (_progressClient is not null && _progressListener is not null)
            _progressClient.RemoveProgressListener(_progressListener);

        _progressListener ??= new CastProgressListener(this);
        _progressClient = remoteMediaClient;
        remoteMediaClient.AddProgressListener(_progressListener, 1000);
    }

    internal void OnProgress(long progressMs, long durationMs)
    {
        var client = _progressClient;
        if (client is null || _loadInProgress)
            return;

        string state;
        switch (client.PlayerState)
        {
            case MediaStatus.PlayerStatePlaying:
                state = "playing";
                break;
            case MediaStatus.PlayerStatePaused:
                state = "paused";
                break;
            case MediaStatus.PlayerStateBuffering:
            case MediaStatus.PlayerStateLoading:
                state = "buffering";
                break;
            default:
                // The receiver also reports IDLE while it starts the stream, and when a newer
                // load (other audio track) replaces the media: only a real end stops the cast.
                state = client.IdleReason is MediaStatus.IdleReasonFinished or MediaStatus.IdleReasonCanceled or MediaStatus.IdleReasonError
                    ? "idle"
                    : "buffering";
                break;
        }

        var volume = _sessionManager?.CurrentCastSession?.Volume ?? 1;
        MediaStatusUpdated?.Invoke(new CastMediaStatus(state, progressMs / 1000d, durationMs / 1000d, volume));
    }

    internal void OnDevicesUpdated()
    {
        if (_mediaRouter is null) return;

        _devices.Clear();
        foreach (var route in _mediaRouter.Routes)
        {
            // A receiver found by the scan stays "disconnected" until it is selected:
            // keep every enabled Cast route, not only the connected one.
            if (route.IsDefault || !route.IsEnabled || string.IsNullOrEmpty(route.Name)) continue;
            if (_mediaRouteSelector is not null && !route.MatchesSelector(_mediaRouteSelector)) continue;

            _devices.Add(new CastDeviceInfo(route.Id, route.Name));
        }

        DevicesDiscovered?.Invoke(_devices);
        StateChanged?.Invoke();
    }

    internal void OnSessionStarted()
    {
        _pendingSessionStart?.TrySetResult(true);
        StateChanged?.Invoke();
    }

    internal void OnSessionStartFailed(int error)
    {
        _logger.LogWarning("Cast session failed to start with error {Error}", error);
        _pendingSessionStart?.TrySetResult(false);
    }

    internal void OnSessionEnded()
    {
        _isCasting = false;
        StateChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_sessionManager is not null && _sessionListener is not null)
        {
            _sessionManager.RemoveSessionManagerListener(_sessionListener);
        }

        if (_mediaRouter is not null && _routerCallback is not null)
        {
            _mediaRouter.RemoveCallback(_routerCallback);
        }
    }

    private sealed class CastSessionManagerListener(AndroidCastService service) : Java.Lang.Object, ISessionManagerListener
    {
        public void OnSessionEnded(Java.Lang.Object p0, int p1) => service.OnSessionEnded();
        public void OnSessionEnding(Java.Lang.Object p0) { }
        public void OnSessionResumeFailed(Java.Lang.Object p0, int p1) => service.OnSessionStartFailed(p1);
        public void OnSessionResumed(Java.Lang.Object p0, bool p1) => service.OnSessionStarted();
        public void OnSessionResuming(Java.Lang.Object p0, string p1) { }
        public void OnSessionStartFailed(Java.Lang.Object p0, int p1) => service.OnSessionStartFailed(p1);
        public void OnSessionStarted(Java.Lang.Object p0, string p1) => service.OnSessionStarted();
        public void OnSessionStarting(Java.Lang.Object p0) { }
        public void OnSessionSuspended(Java.Lang.Object p0, int p1) { }
    }

    private sealed class CastResultCallback(TaskCompletionSource<bool> completed) : Java.Lang.Object, IResultCallback
    {
        public void OnResult(Java.Lang.Object result) =>
            completed.TrySetResult(result.JavaCast<IResult>()?.Status?.IsSuccess == true);
    }

    private sealed class CastProgressListener(AndroidCastService service) : Java.Lang.Object, RemoteMediaClient.IProgressListener
    {
        public void OnProgressUpdated(long progressMs, long durationMs) => service.OnProgress(progressMs, durationMs);
    }

    private sealed class CastMediaRouterCallback(AndroidCastService service) : MediaRouter.Callback
    {
        public override void OnRouteAdded(MediaRouter router, MediaRouter.RouteInfo route) => service.OnDevicesUpdated();
        public override void OnRouteRemoved(MediaRouter router, MediaRouter.RouteInfo route) => service.OnDevicesUpdated();
        public override void OnRouteChanged(MediaRouter router, MediaRouter.RouteInfo route) => service.OnDevicesUpdated();
    }
}
#endif
