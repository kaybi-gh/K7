using Android.Runtime;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using K7.Clients.MAUI.Controls.Video;
using K7.Clients.MAUI.Platforms.Android;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Shared;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.QueryBuilders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace K7.Clients.MAUI;

public partial class BlazorPage
{
    private static IPlayer? _unwrapSource;
    private static IPlayer? _unwrapResult;
    private Android.Views.ViewTreeObserver.IOnGlobalFocusChangeListener? _videoFocusBounceListener;
    private bool _videoFocusBounceAttached;
    private string? _directTrackOverrideUrl;
    private string? _appliedTrackGroupSignature;
    private int _androidSubtitleEnsureGeneration;
    private int _androidSubtitleEnsureSeenGeneration;
    private int _androidSubtitleEnsureAttempts;
    private int _androidHttpTimeoutRetryCount;
    private int _androidDirectPlayRuntimeRetryCount;
    private bool? _androidLastSourceWasHls;
    private int _androidPlaceholderSuppressGeneration;
    private bool _androidRenditionPinned;
    /// <summary>
    /// Ignore Exo STATE_ENDED from Stop()/replace until the new source reaches READY.
    /// <see cref="_openingNativeSource"/> alone is cleared when OpenAndroidExoSource returns,
    /// which is too early for async Ended callbacks (reopens next-episode on the successor).
    /// </summary>
    private bool _suppressExoEndedUntilReady;
    /// <summary>
    /// Set when <see cref="ReleaseExoCodecsBeforeOpen"/> stops the player, until the new source
    /// leaves Idle. That Idle is not a user stop and must not reach the progress report. The
    /// bridge publishes it again on attach, so covering the Stop call alone is not enough.
    /// </summary>
    private bool _suppressExoIdleUntilPrepared;
    private DefaultHttpDataSource.Factory? _exoHttpDataSourceFactory;
    private Dictionary<string, string>? _exoHttpRequestHeaders;
    private ExoPlaybackBridge? _exoPlaybackBridge;
    private CancellationTokenSource? _androidSubtitleWarmCts;
    private AndroidPgsSubtitleLayer? _androidPgsLayer;
    private static DateTime _lastTvBridgeRestartUtc;
    private bool _tvBridgeCheckPosted;
    private int _tvBridgeProbeGeneration;
    partial void InitializePlayerPlatform()
    {
        _playerService.SwitchAudioTrackRequested += OnSwitchAudioTrack;
        _playerService.SwitchSubtitleTrackRequested += OnSwitchSubtitleTrack;
        _playerService.SubtitleTrackChanged += _ => SyncAndroidPgsSubtitles();
        _playerService.SourceChanged += _ =>
        {
            K7HlsRenditionDirector.Use(_playerService.SelectedQuality);
            SyncAndroidPgsSubtitles();
        };
        _playerService.RenditionLockRequested += quality =>
            MainThread.BeginInvokeOnMainThread(() => ApplyAndroidRenditionLock(quality));
    }

    /// <summary>
    /// Embedded PGS on an HLS stream is not in the playlist: the overlay draws it from the
    /// .sup sidecar. Direct Play keeps the track in the file, where ExoPlayer renders it.
    /// </summary>
    private void SyncAndroidPgsSubtitles()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(SyncAndroidPgsSubtitles);
            return;
        }

        var source = _playerService.Source;
        var track = _playerService.SelectedSubtitleTrack;
        if (!_playerService.IsVisible
            || track is null
            || source?.IndexedFileId is not Guid fileId
            || !ClientBitmapSubtitles.ShouldDraw(track, source.MimeType, source.Url))
        {
            _androidPgsLayer?.Stop();
            return;
        }

        _androidPgsLayer ??= new AndroidPgsSubtitleLayer(
            () => NativePlayer.Handler?.PlatformView is Android.Views.View view ? FindPlayerView(view) : null,
            GetExoPlaybackPositionSeconds);
        _androidPgsLayer.Show(
            fileId,
            track.Index,
            PgsSubtitleLoader.ForServer(
                _k7ServerService.HttpClient,
                relative => _k7ServerService.GetAbsoluteUri(relative),
                fileId,
                track.Index));
    }

    /// <summary>
    /// While video is visible with native chrome, always consume DPAD (never leak to WebView).
    /// </summary>
    internal bool TryForwardTvVideoDpad(Android.Views.KeyEvent e)
    {
        if (!_playerService.IsVisible)
            return false;

        if (MauiNativeVideoChrome.IsEnabled)
        {
            var key = MapAndroidDpadKey(e);
            if (key is null)
            {
                // Unknown directional-ish codes: still swallow so Android View focus cannot
                // jump onto transport Buttons underneath the next-episode offer.
                NativeVideoDebug.Log("Dpad unmapped keyCode=" + (int)e.KeyCode + " consumed");
                return true;
            }

            var isKeyUp = e.Action == Android.Views.KeyEventActions.Up;
            if (e.Action == Android.Views.KeyEventActions.Down && e.RepeatCount > 0)
                return true;

            // Always consume while native chrome owns video - even if a specific key is a no-op.
            NativeVideoDebug.Log(
                "Dpad key=" + key + " up=" + isKeyUp + " repeat=" + e.RepeatCount
                + " focusWeb=" + HasWebViewWindowFocus()
                + " nep=" + (_nativeOverlay?.IsNextEpisodeOfferVisible == true)
                + " modal=" + (_nativeOverlay?.IsInputModalActive == true));
            _ = TryHandleNativeVideoKey(key, isKeyUp);
            return true;
        }

        NotifyTvRemoteDpad(e);
        return true;
    }

    /// <summary>
    /// TV shell (select-profile and the rest of the app): when the WebView lost window
    /// focus after standby, D-pad never reaches spatial nav. Inject it until focus returns.
    /// </summary>
    internal bool TryForwardTvShellDpad(Android.Views.KeyEvent e)
    {
        if (_playerService.IsVisible || HasWebViewWindowFocus())
            return false;

        if (!AndroidTelevision.IsDeviceTelevision())
            return false;

        var arrow = e.KeyCode switch
        {
            Android.Views.Keycode.DpadLeft or Android.Views.Keycode.SystemNavigationLeft => "ArrowLeft",
            Android.Views.Keycode.DpadRight or Android.Views.Keycode.SystemNavigationRight => "ArrowRight",
            Android.Views.Keycode.DpadUp or Android.Views.Keycode.SystemNavigationUp => "ArrowUp",
            Android.Views.Keycode.DpadDown or Android.Views.Keycode.SystemNavigationDown => "ArrowDown",
            _ => null
        };
        if (arrow is null)
            return false;

        // Key-up has nothing to do once the down was injected. Still consume it so it
        // cannot land on a focusable PlayerView behind the page.
        if (e.Action != Android.Views.KeyEventActions.Down)
            return true;

        BounceWindowFocusToWebView();

        var keyCode = (int)e.KeyCode;
        var arrowJson = System.Text.Json.JsonSerializer.Serialize(arrow, K7.Clients.Shared.Serialization.ClientJsonContext.Default.String);
        var repeat = e.RepeatCount > 0 ? "true" : "false";
        TryEvaluateWebViewJs(
            "try{if(window.K7&&K7.dispatchTvShellDpad)K7.dispatchTvShellDpad("
            + arrowJson
            + ","
            + keyCode
            + ","
            + repeat
            + ");}catch(e){}");
        return true;
    }

    private static string? MapAndroidDpadKey(Android.Views.KeyEvent e) =>
        e.KeyCode switch
        {
            Android.Views.Keycode.DpadLeft or Android.Views.Keycode.SystemNavigationLeft => "dpad_left",
            Android.Views.Keycode.DpadRight or Android.Views.Keycode.SystemNavigationRight => "dpad_right",
            Android.Views.Keycode.DpadUp or Android.Views.Keycode.SystemNavigationUp => "dpad_up",
            Android.Views.Keycode.DpadDown or Android.Views.Keycode.SystemNavigationDown => "dpad_down",
            _ => null
        };

    internal bool HasWebViewWindowFocus()
    {
        try
        {
            if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
                return false;
            return webView.IsFocused || webView.HasFocus;
        }
        catch
        {
            return false;
        }
    }


    internal void EnsureVideoSurfaceNotFocusable()
    {
        SuppressNativeVideoFocus();
        try
        {
            // MediaElement remaps PlayerView on layout / first frame and can restore
            // Focusable=true after the one-shot call at open.
            if (NativePlayer.Handler?.PlatformView is Android.Views.View view)
                view.Post(SuppressNativeVideoFocus);
        }
        catch
        {
        }
    }

    private void OnNativeVideoFirstFrame()
    {
        if (!_playerService.IsVisible)
        {
            SuppressAndroidPlayerViewPlaceholder();
            return;
        }

        EnsureVideoSurfaceNotFocusable();

        var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        var playerView = platformView is null ? null : FindPlayerView(platformView);
        AndroidExoHlsTuning.ReapplyHardwareOverlayFlatten(playerView);
        ScheduleAndroidSubtitleEnsure();
        LogVideoSurfaceSnapshot("first-frame");

        var source = _playerService.Source;
        var holdRemuxSeek = NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
            _playerService.SelectedQuality?.IsOriginal == true,
            StreamingSourceKind.IsHls(source?.MimeType, source?.Url),
            _chainedSeekTargetSeconds is not null,
            DateTime.UtcNow - _chainedSeekUtc);
        if (holdRemuxSeek
            && _chainedSeekTargetSeconds is double seekTarget
            && !NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(
                GetExoPlaybackPositionSeconds(),
                seekTarget))
        {
            NativeVideoDebug.Log(
                "SeekSpinner keep firstFrame pos="
                + GetExoPlaybackPositionSeconds().ToString("F1")
                + "s target="
                + seekTarget.ToString("F1")
                + "s");
            return;
        }

        _nativeOverlay?.NotifyFirstFrameReady();
    }

    internal void LogVideoSurfaceSnapshot(string reason, VisualElement? extra = null)
    {
        try
        {
            var activity = Platform.CurrentActivity;
            var current = activity?.CurrentFocus;
            var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
            var playerView = platformView is null ? null : FindPlayerView(platformView);
            var surface = playerView?.VideoSurfaceView;
            var subtitle = playerView?.SubtitleView;
            var extraView = extra?.Handler?.PlatformView as Android.Views.View;
            var overlayView = _nativeOverlay?.Handler?.PlatformView as Android.Views.View;
            var webView = blazorWebView.Handler?.PlatformView as global::Android.Webkit.WebView;

            NativeVideoDebug.Warn(
                "Snap " + reason
                + " " + AndroidExoPlaybackStats.FormatCountersLine()
                + " chrome=" + (_nativeOverlay?.IsChromeVisible == true)
                + " currentFocus=" + DescribeAndroidView(current)
                + " player=" + DescribeAndroidView(playerView)
                + " surface=" + DescribeAndroidView(surface)
                + " subtitle=" + DescribeAndroidView(subtitle)
                + " extra=" + DescribeAndroidView(extraView)
                + " overlay=" + DescribeAndroidView(overlayView)
                + " webView=" + DescribeAndroidView(webView)
                + " webMauiVis=" + blazorWebView.IsVisible);

            if (reason.Contains("settings", StringComparison.Ordinal)
                || reason == "chrome-hide"
                || reason == "first-frame")
            {
                LogFocusableChildren("player", playerView);
                LogFocusableChildren("extra", extraView);
            }
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Warn("Snap " + reason + " fail " + ex.GetType().Name);
        }
    }

    private static string DescribeAndroidView(Android.Views.View? view)
    {
        if (view is null)
            return "null";

        var name = view.Class?.SimpleName ?? view.GetType().Name;
        return name
            + " " + view.Width + "x" + view.Height
            + " vis=" + view.Visibility
            + " foc=" + view.Focusable
            + " has=" + view.HasFocus
            + " win=" + view.HasWindowFocus
            + " shown=" + view.IsShown;
    }

    private static void LogFocusableChildren(string label, Android.Views.View? root)
    {
        if (root is null)
            return;

        var n = 0;
        void Walk(Android.Views.View view)
        {
            if (n >= 24)
                return;

            if (view.Focusable || view.HasFocus)
            {
                n++;
                NativeVideoDebug.Warn("  focusable[" + label + "] " + DescribeAndroidView(view));
            }

            if (view is not Android.Views.ViewGroup group)
                return;

            for (var i = 0; i < group.ChildCount && n < 24; i++)
            {
                var child = group.GetChildAt(i);
                if (child is not null)
                    Walk(child);
            }
        }

        Walk(root);
    }

    internal bool TryEvaluateWebViewJs(string script)
    {
        try
        {
            if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
                return false;

            webView.EvaluateJavascript(script, null);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal void RecoverAfterAndroidHostResume()
    {
        if (_playerService.IsVisible)
            return;

        if (MauiNativeVideoChrome.BackgroundUiPaused)
        {
            RestoreBlazorWebViewAfterNativeVideo();
            if (MauiNativeVideoChrome.BackgroundUiPaused)
                MauiNativeVideoChrome.SetBackgroundUiPaused(false);
        }

        if (AppReadySignal.IsSignaled)
        {
            if (AndroidStartupLottieOverlay.IsShown)
                AndroidStartupLottieOverlay.Dismiss();

            if (SplashOverlay is { IsVisible: true })
            {
                SplashOverlay.IsVisible = false;
                RootGrid.Children.Remove(SplashOverlay);
            }
        }

        blazorWebView.IsVisible = true;
        blazorWebView.Opacity = 1;
        blazorWebView.InputTransparent = false;

        try
        {
            if (blazorWebView.Handler?.PlatformView is global::Android.Webkit.WebView webView)
            {
                // pauseTimers is process-wide. Standby can pause them without a matching resume,
                // which leaves the last frame up and drops every remote key.
                webView.ResumeTimers();
                webView.OnResume();
                webView.Focusable = true;
                webView.FocusableInTouchMode = true;
                EnsureVideoSurfaceNotFocusable();
                webView.RequestFocus();
                webView.Post(BounceWindowFocusToWebView);
                webView.PostDelayed(BounceWindowFocusToWebView, 300);
            }
        }
        catch
        {
        }

        AndroidOverlayComposition.Reset(blazorWebView);

        if (!AppReadySignal.IsSignaled)
            return;

        TryEvaluateWebViewJs(
            "try{if(window.K7&&K7.recoverAfterHostResume)K7.recoverAfterHostResume();}catch(e){}");

        // AppReady fires at SelectProfile OnInitialized, before the first paint. Probing the
        // dispatcher then times out on a page that is simply still booting, and the restart
        // tears down a half-built WebView (select-profile painted over a page that keeps the
        // remote). Only a page that has painted can be judged dead.
        if (AndroidTelevision.IsDeviceTelevision() && FirstPaintSignal.IsSignaled)
            ScheduleTvBridgeHealthCheck();
    }

    /// <summary>
    /// Window focus arrives after OnResume. RequestFocus during OnResume is ignored,
    /// so the painted page never receives the remote until the window is focused.
    /// </summary>
    internal void RestoreInputAfterWindowFocus()
    {
        if (_playerService.IsVisible)
            return;

        try
        {
            if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
                return;

            webView.ResumeTimers();
            webView.OnResume();
            webView.Focusable = true;
            webView.FocusableInTouchMode = true;
            if (webView.HasFocus)
                return;

            EnsureVideoSurfaceNotFocusable();
            webView.RequestFocus();
        }
        catch
        {
        }
    }

    private void ScheduleTvBridgeHealthCheck()
    {
        if (_tvBridgeCheckPosted)
            return;

        if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
            return;

        _tvBridgeCheckPosted = true;
        var generation = ++_tvBridgeProbeGeneration;
        webView.PostDelayed(() =>
        {
            if (generation != _tvBridgeProbeGeneration)
                return;

            _ = ProbeTvBridgeAsync(webView, generation);
        }, 400);
    }

    private async Task ProbeTvBridgeAsync(global::Android.Webkit.WebView webView, int generation)
    {
        try
        {
            var jsAlive = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            webView.EvaluateJavascript(
                "(function(){try{return !!(window.K7&&K7.isBridgeAlive&&K7.isBridgeAlive());}catch(e){return false;}})()",
                new JsStringCallback(result => jsAlive.TrySetResult(IsJsBridgeAliveResult(result))));

            var jsDone = await Task.WhenAny(jsAlive.Task, Task.Delay(1200)).ConfigureAwait(false);
            if (generation != _tvBridgeProbeGeneration)
                return;

            if (jsDone != jsAlive.Task || !jsAlive.Task.Result)
            {
                RestartTvBridge();
                return;
            }

            // isBridgeAlive only proves the script loaded. A painted select-profile page
            // can still have a wedged Blazor dispatcher (remote clicks do nothing).
            var dispatch = blazorWebView.TryDispatchAsync(async sp =>
            {
                var js = sp.GetRequiredService<IJSRuntime>();
                var alive = await js.InvokeAsync<bool>("K7.isBridgeAlive");
                if (!alive)
                    throw new InvalidOperationException("K7 bridge is not alive");
            });

            var dispatchDone = await Task.WhenAny(dispatch, Task.Delay(2000)).ConfigureAwait(false);
            if (generation != _tvBridgeProbeGeneration)
                return;

            if (dispatchDone != dispatch || dispatch.IsFaulted || dispatch.IsCanceled || !dispatch.Result)
                RestartTvBridge();
        }
        catch (Exception)
        {
            if (generation == _tvBridgeProbeGeneration)
                RestartTvBridge();
        }
        finally
        {
            if (generation == _tvBridgeProbeGeneration)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (generation == _tvBridgeProbeGeneration)
                        _tvBridgeCheckPosted = false;
                });
            }
        }
    }

    private void RestartTvBridge()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!IsCurrentBlazorPage() || _playerService.IsVisible || !FirstPaintSignal.IsSignaled)
                return;

            if (DateTime.UtcNow - _lastTvBridgeRestartUtc < TimeSpan.FromSeconds(20))
                return;

            _tvBridgeProbeGeneration++;
            _lastTvBridgeRestartUtc = DateTime.UtcNow;
            if (Microsoft.Maui.Controls.Application.Current is App app)
                app.Restart();
        });
    }

    private bool IsCurrentBlazorPage() =>
        ReferenceEquals(AndroidBlazorHost.PageFor(Platform.CurrentActivity), this);

    private static bool IsJsBridgeAliveResult(string? result)
    {
        if (string.IsNullOrEmpty(result))
            return false;

        return result.Contains("true", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class JsStringCallback : Java.Lang.Object, Android.Webkit.IValueCallback
    {
        private readonly Action<string?> _onValue;

        public JsStringCallback(Action<string?> onValue) => _onValue = onValue;

        public void OnReceiveValue(Java.Lang.Object? value) => _onValue(value?.ToString());
    }

    private void NotifyTvRemoteDpad(Android.Views.KeyEvent e)
    {
        var arrow = e.KeyCode switch
        {
            Android.Views.Keycode.DpadLeft => "ArrowLeft",
            Android.Views.Keycode.DpadRight => "ArrowRight",
            Android.Views.Keycode.DpadUp => "ArrowUp",
            Android.Views.Keycode.DpadDown => "ArrowDown",
            _ => null
        };
        if (arrow is null)
            return;

        // Ignore native key-repeat: one down starts a JS hold interval, up stops it.
        // Flooding EvaluateJavascript with repeats makes scrub continue long after release.
        if (e.Action == Android.Views.KeyEventActions.Down && e.RepeatCount > 0)
            return;

        var keyCode = (int)e.KeyCode;
        var arrowJson = System.Text.Json.JsonSerializer.Serialize(arrow, K7.Clients.Shared.Serialization.ClientJsonContext.Default.String);

        MainThread.BeginInvokeOnMainThread(() =>
        {
            string script;
            if (e.Action == Android.Views.KeyEventActions.Up)
            {
                script = "try{if(window.K7&&K7.tvDpadHoldStop)K7.tvDpadHoldStop(true);}catch(e){}";
            }
            else
            {
                script =
                    "try{if(window.K7&&K7.tvDpadHoldStart)K7.tvDpadHoldStart("
                    + arrowJson
                    + ","
                    + keyCode
                    + ");else if(window.K7&&K7.dispatchTvArrowKey)K7.dispatchTvArrowKey("
                    + arrowJson
                    + ",'keydown',"
                    + keyCode
                    + ",false);}catch(e){}";
            }

            if (!TryEvaluateWebViewJs(script))
                return;
        });
    }


    partial void ConfigureNativeVideoPlayerAfterOpen()
    {
        _directTrackOverrideUrl = null;
        _appliedTrackGroupSignature = null;
        _androidSubtitleEnsureGeneration++;
        _androidSubtitleEnsureAttempts = 0;
        var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        var playerView = platformView is null ? null : FindPlayerView(platformView);
        var invalidateSelections = CurrentExoInvalidateSelectionsOnCapabilitiesChange();
        AndroidExoHlsTuning.TryInstallTunedPlayer(NativePlayer, playerView, invalidateSelections);

        var player = GetPlayer(NativePlayer);
        ApplyAndroidHlsAvSyncSettings(player);
        AttachExoPlaybackBridge(player);
        if (player is IExoPlayer exo)
        {
            AndroidExoHlsTuning.ApplyPlaybackSurfaceTuning(exo, playerView, invalidateSelections);
            TryPublishExoTimelineFromPlayer(exo);
            ApplyPendingAndroidSubtitleStyle();
        }
        SetVideoFocusOwnership(active: true);
        SyncAndroidPgsSubtitles();
    }

    internal void ApplyPendingAndroidSubtitleStyle()
    {
        var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        var playerView = platformView is null ? null : FindPlayerView(platformView);
        AndroidExoSubtitleStyle.Apply(playerView, AndroidSubtitleStyle.GetSettings());
    }

    partial void DetachPlayerPlatform()
    {
        _directTrackOverrideUrl = null;
        _appliedTrackGroupSignature = null;
        _androidSubtitleWarmCts?.Cancel();
        _androidSubtitleWarmCts = null;
        _androidPgsLayer?.Stop();
        if (_exoPlaybackBridge is not null)
        {
            _exoPlaybackBridge.FirstFrameRendered = null;
            _exoPlaybackBridge.TracksChanged = null;
            _exoPlaybackBridge.PositionHeard = null;
            _exoPlaybackBridge.DurationHeard = null;
            _exoPlaybackBridge.PlaybackStateHeard = null;
            _exoPlaybackBridge.PlaybackErrorHeard = null;
            _exoPlaybackBridge.BufferedHeard = null;
        }
        _exoPlaybackBridge?.Detach();
        AndroidExoPlaybackStats.Detach();
        AndroidDisplayAfr.Restore();
    }

    // LibVLC Android removed; ExoPlayer owns Direct/HLS/local.
    internal void ReleaseSidecarTextSubtitles() { }
    internal void NotifySidecarTextSubtitles(bool ready) { }

    private void BindAndroidExoPlayerWithLongHttpTimeouts(string url)
    {
        if (LocalPlaybackUrl.IsLocalFile(url))
            return;

        const int connectTimeoutMs = 60_000;
        const int readTimeoutMs = 120_000;

        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
            {
                NativeVideoDebug.Log("BindExo no player type=" + (player?.GetType().Name ?? "null"));
                return;
            }

            var httpFactory = GetOrCreateExoHttpDataSourceFactory(connectTimeoutMs, readTimeoutMs);
            ApplyExoPlayerHttpAuthHeaders();

            var mediaItem = MediaItem.FromUri(url)!;
            var mediaSource = AndroidExoHlsTuning.CreateStreamingMediaSource(httpFactory, mediaItem, url);
            if (mediaSource is null)
            {
                NativeVideoDebug.Log("BindExo no media source");
                return;
            }

            exo.PlayWhenReady = true;
            exo.SetMediaSource(mediaSource);
            K7HlsRenditionDirector.Use(_playerService.SelectedQuality);
            exo.Prepare();
            // Start with text off so an AUTOSELECT/forced HLS subtitle rendition cannot
            // auto-load and 503-stall before the sidecar VTT is extracted. The explicit
            // (warm-gated) selection re-enables it once the server can serve the cues.
            TryDisableAndroidTextTrack(exo);
            ApplyAndroidHlsAvSyncSettings(exo);
            AttachExoPlaybackBridge(exo);
            TryPublishExoTimelineFromPlayer(exo);
            ApplyPendingAndroidSubtitleStyle();
            _androidHttpTimeoutRetryCount = 0;

            // Do not PostDelayed SetMediaSource again: a second Prepare resets HLS to
            // startSeconds/segment boundaries (~1015s jumps), fights PendingSeek, and blinks.
            // Long timeouts are already on this bind; MediaFailed auth path rebinds explicitly.
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Log("BindExo failed " + ex.GetType().Name + " " + ex.Message);
        }
    }

    /// <summary>
    /// Drive HTTP Direct Play / HLS from the tuned Exo instance. Skip MediaElement.Source so
    /// CommunityToolkit does not open a second pipeline and tick IPlayerListener on the UI thread.
    /// Local files still use MediaElement.FromUri(file://).
    /// </summary>
    private void OpenAndroidExoSource(string url)
    {
        _suppressExoEndedUntilReady = true;
        NativePlayer.ShouldAutoPlay = true;
        CancelAndroidPlaceholderReSuppress();
        ClearChainedSeekTarget();

        // URL only: a leftover HLS mime on /direct-stream must not skip the surface reset.
        var isHls = StreamingSourceKind.IsHls(mimeType: null, url);
        var switchedPipeline = _androidLastSourceWasHls is bool previousWasHls && previousWasHls != isHls;

        var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        var playerView = platformView is null ? null : FindPlayerView(platformView);
        AndroidExoHlsTuning.RestoreVideoSurfaceForPlayback(playerView);
        try
        {
            if (platformView is not null)
                platformView.Visibility = Android.Views.ViewStates.Visible;
        }
        catch
        {
        }

        if (switchedPipeline)
        {
            AndroidExoHlsTuning.PrepareSurfaceForPipelineSwitch(playerView);
            NativeVideoDebug.Log(
                "OpenNativePlayerSource pipeline switch hls=" + isHls
                + " url=" + (LocalPlaybackUrl.IsLocalFile(url) ? "file" : "http"));
        }

        _androidLastSourceWasHls = isHls;
        var needToolkitSource = LocalPlaybackUrl.IsLocalFile(url)
            || NativePlayer.Handler?.PlatformView is null;

        NativePlayer.Stop();
        ReleaseExoCodecsBeforeOpen();
        NativeVideoDebug.Log(
            "OpenNativePlayerSource local=" + LocalPlaybackUrl.IsLocalFile(url)
            + " host=exo toolkitSource=" + needToolkitSource
            + " url=" + (LocalPlaybackUrl.IsLocalFile(url) ? "file" : "http"));
        ConfigureNativeVideoPlayerAfterOpen();

        platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        playerView = platformView is null ? null : FindPlayerView(platformView);
        AndroidExoHlsTuning.ReattachPlayerToSurfaceBeforePrepare(playerView, GetPlayer(NativePlayer));
        if (switchedPipeline)
            AndroidExoHlsTuning.PrepareSurfaceForPipelineSwitch(playerView);

        if (needToolkitSource)
            NativePlayer.Source = CreateMediaSourceWithAuth(url);
        else
            BindAndroidExoPlayerWithLongHttpTimeouts(url);

        if (!TrySetAndroidVideoPlayWhenReady(true))
            NativePlayer.Play();
    }

    /// <summary>
    /// SetMediaSource on a player that is not idle keeps its MediaCodec and only flushes it.
    /// Some TV decoders do not survive that after end of stream: the next episode drops frames
    /// or freezes while the audio goes on. MediaElement.Stop does nothing here because HTTP
    /// playback never sets MediaElement.Source, so stop Exo itself to release the codecs.
    /// Must run before the surface is reattached.
    /// </summary>
    private void ReleaseExoCodecsBeforeOpen()
    {
        _suppressExoIdleUntilPrepared = false;
        try
        {
            if (UnwrapPlayer(GetPlayer(NativePlayer)) is not IExoPlayer exo
                || exo.PlaybackState == ExoPlaybackStateMapping.StateIdle)
            {
                return;
            }

            _suppressExoIdleUntilPrepared = true;
            exo.Stop();
            NativeVideoDebug.Log("ReleaseExoCodecs before open");
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Log("ReleaseExoCodecs failed " + ex.GetType().Name + " " + ex.Message);
        }
    }

    internal bool TrySetAndroidVideoPlayWhenReady(bool play)
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return false;

            exo.PlayWhenReady = play;
            if (play)
                exo.Play();
            else
                exo.Pause();
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal bool TryStopAndroidVideo()
    {
        // Created on first play: nothing to stop when the page goes away before any video.
        if (_nativePlayer is null)
            return false;

        try
        {
            SuppressAndroidPlayerViewPlaceholder();
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return false;

            exo.PlayWhenReady = false;
            exo.Stop();
            exo.ClearMediaItems();
            _androidLastSourceWasHls = null;
            ClearChainedSeekTarget();
            SuppressAndroidPlayerViewPlaceholder();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Setting NativePlayer.Source = null on close can raise a late ExoPlayer error that
    // PlayerView renders (default artwork + "media could not be loaded"). The error is
    // posted after our synchronous suppression, so re-hide the chrome on the next frames.
    internal void CancelAndroidPlaceholderReSuppress() =>
        _androidPlaceholderSuppressGeneration++;

    internal void ScheduleAndroidPlaceholderReSuppress()
    {
        try
        {
            SuppressAndroidPlayerViewPlaceholder();
            if (NativePlayer.Handler?.PlatformView is not Android.Views.View platformView)
                return;

            var generation = ++_androidPlaceholderSuppressGeneration;
            void ReSuppressIfStillHidden()
            {
                if (generation != _androidPlaceholderSuppressGeneration)
                    return;
                if (_playerService.IsVisible)
                    return;
                SuppressAndroidPlayerViewPlaceholder();
            }

            platformView.PostDelayed(ReSuppressIfStillHidden, 120);
            platformView.PostDelayed(ReSuppressIfStillHidden, 450);
            platformView.PostDelayed(ReSuppressIfStillHidden, 900);
            platformView.PostDelayed(ReSuppressIfStillHidden, 1800);
        }
        catch
        {
        }
    }

    internal void SuppressAndroidPlayerViewPlaceholder()
    {
        if (_nativePlayer is null)
            return;

        try
        {
            var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
            var playerView = platformView is null ? null : FindPlayerView(platformView);
            AndroidExoHlsTuning.SuppressPlayerViewPlaceholder(playerView);
            AndroidExoHlsTuning.DropKeptPlayerContent(playerView);
            if (platformView is not null)
                platformView.Visibility = Android.Views.ViewStates.Gone;
        }
        catch
        {
        }
    }

    internal bool TrySetAndroidVideoSpeed(double rate)
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return false;

            var speed = (float)Math.Clamp(rate, 0.25, 4);
            // Compressed audio offload cannot be time-stretched, so on Direct Play (offloaded
            // original track) a non-1x rate is silently ignored. Drop offload while speeding
            // so the decoded PCM + Sonic path applies the rate; restore it at 1x.
            AndroidExoHlsTuning.SetAudioOffloadForSpeed(
                exo,
                speed,
                CurrentExoInvalidateSelectionsOnCapabilitiesChange());
            var pitch = exo.PlaybackParameters?.Pitch ?? 1f;
            exo.PlaybackParameters = new PlaybackParameters(speed, pitch);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal bool IsAndroidExoHostActive() => UnwrapPlayer(GetPlayer(NativePlayer)) is IExoPlayer;

    /// <summary>
    /// Capability reselection is only safe to leave on for muxed Direct Play of a
    /// passthrough codec. HLS (AAC remux) hits the Media3 null-period seek.
    /// </summary>
    private bool CurrentExoInvalidateSelectionsOnCapabilitiesChange()
    {
        var source = _playerService.Source;
        var url = source?.Url;
        var isDirectPlay = !string.IsNullOrEmpty(url)
            && !StreamingSourceKind.IsHls(source?.MimeType, url);
        var passthrough = true;
        try
        {
            passthrough = Preferences.Default.Get(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH.Name, true);
        }
        catch
        {
        }

        return AndroidExoPlaybackPolicy.ShouldInvalidateSelectionsOnRendererCapabilitiesChange(
            isDirectPlay,
            passthrough,
            _playerService.SelectedAudioTrack?.Codec);
    }

    private void RefreshExoCapabilityReselection(IExoPlayer exo)
    {
        var speed = exo.PlaybackParameters?.Speed ?? 1f;
        AndroidExoHlsTuning.SetAudioOffloadForSpeed(
            exo,
            speed,
            CurrentExoInvalidateSelectionsOnCapabilitiesChange());
    }

    internal bool AndroidExoPlayerHasError()
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            return player?.PlayerError is not null;
        }
        catch
        {
            return false;
        }
    }

    private DefaultHttpDataSource.Factory GetOrCreateExoHttpDataSourceFactory(int connectTimeoutMs, int readTimeoutMs)
    {
        if (_exoHttpDataSourceFactory is not null)
            return _exoHttpDataSourceFactory;

        _exoHttpRequestHeaders = new Dictionary<string, string>(StringComparer.Ordinal);
        _exoHttpDataSourceFactory = new DefaultHttpDataSource.Factory()!
            .SetConnectTimeoutMs(connectTimeoutMs)!
            .SetReadTimeoutMs(readTimeoutMs)!
            .SetAllowCrossProtocolRedirects(true)!;
        return _exoHttpDataSourceFactory;
    }

    /// <summary>
    /// Push the current Bearer into the shared Exo HTTP factory. Segment requests created after
    /// this call pick up the new token without SetMediaSource (avoids periodic buffer stalls).
    /// </summary>
    private void ApplyExoPlayerHttpAuthHeaders()
    {
        _exoHttpRequestHeaders ??= new Dictionary<string, string>(StringComparer.Ordinal);
        var authValue = ResolveNativePlayerAuthorizationHeader();
        if (!string.IsNullOrEmpty(authValue))
            _exoHttpRequestHeaders["Authorization"] = authValue;
        else
            _exoHttpRequestHeaders.Remove("Authorization");

        _exoHttpDataSourceFactory?.SetDefaultRequestProperties(_exoHttpRequestHeaders);
    }

    /// <summary>
    /// Rebind ExoPlayer with the current access token and seek back so a token rotation
    /// (or 401 MediaFailed) does not restart the movie at 0:00.
    /// </summary>
    private void RebindAndroidNativeVideoPreservingPosition(string url, double resumeAtSeconds)
    {
        if (resumeAtSeconds > 1 && _playerService.Source is { } source)
            source.PendingSeekTime = resumeAtSeconds;

        BindAndroidExoPlayerWithLongHttpTimeouts(url);
        if (!TrySetAndroidVideoPlayWhenReady(true))
            NativePlayer.Play();

        if (resumeAtSeconds > 1)
            SeekNativeVideoAsync(resumeAtSeconds).FireAndForget();
    }

    private async Task RetryAndroidDirectPlayAfterRuntimeCheckAsync(string url, double resumeAt)
    {
        try
        {
            await Task.Delay(400);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (!_playerService.IsVisible)
                    return;
                if (!string.Equals(_playerService.Source?.Url, url, StringComparison.Ordinal))
                    return;

                NativeVideoDebug.Log("RetryDirectPlay after 1004 resumeAt=" + resumeAt.ToString("F1"));
                RebindAndroidNativeVideoPreservingPosition(url, resumeAt);
                ReportNativePlaybackIssue(
                    "NativePlayer.DirectPlayRuntimeRetry",
                    "resumeAt=" + resumeAt.ToString("F1") + "s url=" + RedactUrl(url));
            });
        }
        catch
        {
        }
    }

    private void BindAndroidExoPlayerWithLongHttpTimeoutsCore(string url, int connectTimeoutMs, int readTimeoutMs)
    {
        if (LocalPlaybackUrl.IsLocalFile(url))
            return;

        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return;

            // Fresh factory for retry path (previous bind may have failed mid-setup).
            _exoHttpDataSourceFactory = null;
            var httpFactory = GetOrCreateExoHttpDataSourceFactory(connectTimeoutMs, readTimeoutMs);
            ApplyExoPlayerHttpAuthHeaders();

            var mediaItem = MediaItem.FromUri(url)!;
            var mediaSource = AndroidExoHlsTuning.CreateStreamingMediaSource(httpFactory, mediaItem, url);
            if (mediaSource is null)
                return;

            exo.PlayWhenReady = true;
            exo.SetMediaSource(mediaSource);
            K7HlsRenditionDirector.Use(_playerService.SelectedQuality);
            exo.Prepare();
            // Start with text off so an AUTOSELECT/forced HLS subtitle rendition cannot
            // auto-load and 503-stall before the sidecar VTT is extracted. The explicit
            // (warm-gated) selection re-enables it once the server can serve the cues.
            TryDisableAndroidTextTrack(exo);
            ApplyAndroidHlsAvSyncSettings(exo);
            AttachExoPlaybackBridge(exo);
        }
        catch (Exception)
        {
            // Best-effort reassert - leave the previous bind in place.
        }
    }


    private double GetExoPlaybackPositionSeconds()
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return 0;

            var posMs = exo.CurrentPosition;
            return posMs > 0 ? posMs / 1000.0 : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private double GetExoPlaybackDurationSeconds()
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return NativePlayer.Duration.TotalSeconds;

            var durMs = exo.Duration;
            if (durMs > 0 && durMs < 864_000_000_000L)
                return durMs / 1000.0;

            return NativePlayer.Duration.TotalSeconds;
        }
        catch (Exception)
        {
            return NativePlayer.Duration.TotalSeconds;
        }
    }

    /// <summary>
    /// Seek via the tuned Exo instance. Remux Original uses EXACT (open-GOP: only t=0 is a
    /// true IDR, so PREVIOUS_SYNC snaps video back while AAC audio seeks). Encode HLS uses
    /// PREVIOUS_SYNC so mid-GOP taps land on a forced IDR.
    /// </summary>
    private Task SeekAndroidVideoAsync(double positionSeconds) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            var resumePlayback = _playerService.PlaybackState
                is Server.Domain.Enums.PlaybackState.Playing
                or Server.Domain.Enums.PlaybackState.Buffering;

            var targetSeconds = Math.Max(0, positionSeconds);
            var duration = _playerService.Duration > 0
                ? _playerService.Duration
                : NativePlayer.Duration.TotalSeconds;
            if (duration > 0)
                targetSeconds = Math.Min(targetSeconds, duration);

            // No-op seeks (auth rebind, soft-subtitle re-apply) still pause ExoPlayer.
            var currentPos = GetExoPlaybackPositionSeconds();
            if (currentPos <= 0)
                currentPos = NativePlayer.Position.TotalSeconds;
            if (currentPos > 0 && Math.Abs(currentPos - targetSeconds) < 0.75)
            {
                if (_playerService.Source is { } nearSource)
                    nearSource.PendingSeekTime = null;
                _nativeOverlay?.HideSeekSpinner();
                NativeVideoDebug.Log(
                    "SeekAndroid skip near-current target=" + targetSeconds.ToString("F1")
                    + "s pos=" + currentPos.ToString("F1") + "s");
                return;
            }

            // Do not floor to a fake 6s grid: video playlists use keyframe-aligned EXTINF.
            RememberSeekTarget(targetSeconds);

            // Spinner only (keep the last frame, no black shutter) while ExoPlayer rebuffers
            // and the server transcodes the seeked window. Cleared by the post-seek first
            // frame (OnRenderedFirstFrame -> NotifyFirstFrameReady).
            _nativeOverlay?.ShowTransientVeil(dimBackground: false);
            NativeVideoDebug.Log(
                "SeekAndroid target=" + targetSeconds.ToString("F1")
                + "s resumePlay=" + resumePlayback
                + " state=" + NativePlayer.CurrentState
                + " pos=" + NativePlayer.Position.TotalSeconds.ToString("F1") + "s");


            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is null)
            {
                _ = SeekMediaElementAsync(
                    NativePlayer,
                    TimeSpan.FromSeconds(targetSeconds),
                    () => _playerService.PlaybackState,
                    t => _playerService.CurrentTime = t,
                    () => OnAfterNativeVideoSeek());
                return;
            }

            EnsureVideoSurfaceNotFocusable();
            ApplyAndroidHlsAvSyncSettings(player);

            // Seek the PlayerView Exo instance. MediaElement.SeekTo can target a stale toolkit
            // reference when PlayerView.Player was replaced, and IExoPlayerInvoker exact-seeks.
            try
            {
                player.SeekTo((long)(targetSeconds * 1000.0));
            }
            catch (Exception)
            {
                try
                {
                    NativePlayer.SeekTo(TimeSpan.FromSeconds(targetSeconds));
                }
                catch (Exception)
                {
                    _ = SeekMediaElementAsync(
                        NativePlayer,
                        TimeSpan.FromSeconds(targetSeconds),
                        () => _playerService.PlaybackState,
                        t => _playerService.CurrentTime = t,
                        () => OnAfterNativeVideoSeek());
                    return;
                }
            }

            // Toolkit SeekTo can reset SeekParameters on some versions - re-apply before Play.
            ApplyAndroidHlsAvSyncSettings(player);

            _playerService.CurrentTime = targetSeconds;

            // Always resume when we interrupted play for scrub/resume. Checking CurrentState
            // alone can skip Play() while ExoPlayer is paused mid-seek (frozen last frame).
            if (resumePlayback && !TrySetAndroidVideoPlayWhenReady(true))
                NativePlayer.Play();

            // Soft invalidate only. Do not null PlayerView.Player here (seek) or after
            // Prepare (HLS to Direct): both detach the surface and leave a black veil.
            TryInvalidateVideoSurface();
            OnAfterNativeVideoSeek();
        });

    private void TryInvalidateVideoSurface()
    {
        try
        {
            var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
            if (platformView is null)
                return;

            var playerView = FindPlayerView(platformView);
            playerView?.Invalidate();
            platformView.Invalidate();
        }
        catch
        {
        }
    }

    /// <summary>
    /// Innermost player behind the toolkit wrappers. The walk probes methods and fields through
    /// Java reflection, and most probes throw, so the result is kept for the same source player.
    /// </summary>
    private static IPlayer? UnwrapPlayer(IPlayer? player)
    {
        if (player is null)
            return null;

        if (ReferenceEquals(player, _unwrapSource)
            && _unwrapResult is Java.Lang.Object cached
            && cached.Handle != IntPtr.Zero)
            return _unwrapResult;

        var result = UnwrapPlayerUncached(player);
        _unwrapSource = player;
        _unwrapResult = result;
        return result;
    }

    private static IPlayer UnwrapPlayerUncached(IPlayer player)
    {
        try
        {
            if (player is not Java.Lang.Object javaObj)
                return player;

            // Always walk wrappers. IExoPlayerInvoker implements IExoPlayer but SeekParameters
            // set on the invoker may not reach ExoPlayerImpl (frozen frame after seek).
            for (var depth = 0; depth < 8; depth++)
            {
                var advanced = false;
                var beforeType = player.GetType().Name;

                foreach (var methodName in new[] { "getWrappedPlayer", "getPlayer", "getInternalPlayer" })
                {
                    Java.Lang.Reflect.Method? method = null;
                    try
                    {
                        method = javaObj.Class.GetMethod(methodName);
                    }
                    catch (Java.Lang.NoSuchMethodException)
                    {
                    }

                    if (method is null)
                        continue;

                    var wrapped = method.Invoke(javaObj);
                    if (wrapped is IPlayer next && !ReferenceEquals(next, player))
                    {
                        player = next;
                        if (next is Java.Lang.Object nextObj)
                            javaObj = nextObj;
                        advanced = true;
                        break;
                    }
                }

                if (!advanced)
                {
                    // Scan declared fields for nested IPlayer (Toolkit wrappers vary by version).
                    for (var cls = javaObj.Class; cls is not null && !advanced; cls = cls.Superclass)
                    {
                        Java.Lang.Reflect.Field[]? fields;
                        try
                        {
                            fields = cls.GetDeclaredFields();
                        }
                        catch
                        {
                            break;
                        }

                        if (fields is null)
                            break;

                        foreach (var field in fields)
                        {
                            try
                            {
                                field.Accessible = true;
                                if (field.Get(javaObj) is IPlayer inner && !ReferenceEquals(inner, player))
                                {
                                    player = inner;
                                    if (inner is Java.Lang.Object innerObj)
                                        javaObj = innerObj;
                                    advanced = true;
                                    break;
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }

                if (!advanced)
                    break;
            }
        }
        catch
        {
        }

        return player;
    }
    partial void OnAfterNativeVideoSeek()
    {
        EnsureVideoSurfaceNotFocusable();
        if (MauiNativeVideoChrome.IsEnabled && _playerService.IsVisible)
            return;

        if (!HasWebViewWindowFocus())
            BounceWindowFocusToWebView();
    }


    private void SetVideoFocusOwnership(bool active)
    {
        EnsureVideoSurfaceNotFocusable();

        if (MauiNativeVideoChrome.IsEnabled && _playerService.IsVisible)
        {
            // Native XAML chrome owns input - do not bounce window focus into the (hidden)
            // WebView. Keep the global-focus listener so PlayerView/SurfaceView cannot hold
            // window focus (Amlogic drops HEVC frames when the video surface is focused).
            AttachVideoFocusBounceListener();
            SuppressWebViewFocusForNativeChrome();
            return;
        }

        if (active)
        {
            AttachVideoFocusBounceListener();
            BounceWindowFocusToWebView();
        }
        else
        {
            DetachVideoFocusBounceListener();
            BounceWindowFocusToWebView();
        }
    }

    private void SuppressWebViewFocusForNativeChrome()
    {
        try
        {
            if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
                return;

            webView.Focusable = false;
            webView.FocusableInTouchMode = false;
            if (webView.IsFocused)
                webView.ClearFocus();
        }
        catch
        {
        }
    }

    private void AttachVideoFocusBounceListener()
    {
        if (_videoFocusBounceAttached)
            return;

        try
        {
            var activity = Platform.CurrentActivity;
            var decor = activity?.Window?.DecorView;
            var observer = decor?.ViewTreeObserver;
            if (observer is null || !observer.IsAlive)
                return;

            _videoFocusBounceListener ??= new VideoFocusBounceListener(this);
            observer.AddOnGlobalFocusChangeListener(_videoFocusBounceListener);
            _videoFocusBounceAttached = true;
        }
        catch (Exception)
        {
        }
    }

    private void DetachVideoFocusBounceListener()
    {
        if (!_videoFocusBounceAttached)
            return;

        try
        {
            var activity = Platform.CurrentActivity;
            var decor = activity?.Window?.DecorView;
            var observer = decor?.ViewTreeObserver;
            if (observer is not null && observer.IsAlive && _videoFocusBounceListener is not null)
                observer.RemoveOnGlobalFocusChangeListener(_videoFocusBounceListener);
        }
        catch
        {
        }

        _videoFocusBounceAttached = false;
    }

    private void OnVideoGlobalFocusChanged(Android.Views.View? oldFocus, Android.Views.View? newFocus)
    {
        if (!_playerService.IsVisible)
            return;

        NativeVideoDebug.Warn(
            "Focus " + DescribeAndroidView(oldFocus)
            + " -> " + DescribeAndroidView(newFocus)
            + " " + AndroidExoPlaybackStats.FormatCountersLine());

        if (MauiNativeVideoChrome.IsEnabled)
        {
            // Software DPAD rings on the overlay. If the video surface grabbed window focus
            // (chrome hidden + overlay GONE, or MediaElement remapped Focusable), strip it.
            // Do not RequestFocus the hidden WebView: that steals TV keys from native chrome.
            if (newFocus is not null && IsNativePlayerDescendant(newFocus))
                EnsureVideoSurfaceNotFocusable();
            return;
        }

        if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
            return;

        // Paint-only video: never allow PlayerView/TextureView (or anything else) to keep
        // window focus while Blazor owns the HUD. Do not touch DOM focus.
        if (newFocus is null || IsDescendantOf(webView, newFocus))
            return;

        EnsureVideoSurfaceNotFocusable();
        BounceWindowFocusToWebView();
    }

    private bool IsNativePlayerDescendant(Android.Views.View node)
    {
        try
        {
            if (NativePlayer.Handler?.PlatformView is not Android.Views.View root)
                return false;
            return IsDescendantOf(root, node);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsDescendantOf(Android.Views.View root, Android.Views.View? node)
    {
        var current = node;
        while (current is not null)
        {
            if (ReferenceEquals(current, root))
                return true;
            current = current.Parent as Android.Views.View;
        }

        return false;
    }

    /// <summary>
    /// Restore Android window focus to the WebView without wiping document.activeElement
    /// (never EvaluateJavascript overlay.focus - that breaks OK on close/play).
    /// </summary>
    private void BounceWindowFocusToWebView()
    {
        try
        {
            if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView webView)
                return;

            webView.Focusable = true;
            webView.FocusableInTouchMode = true;
            if (!webView.IsFocused)
                webView.RequestFocus();
        }
        catch
        {
        }
    }


    private void SuppressNativeVideoFocus()
    {
        try
        {
            if (NativePlayer.Handler?.PlatformView is not Android.Views.View leftover)
                return;

            leftover.ClearFocus();
            DisableFocusRecursive(leftover);
            leftover.ClearFocus();
        }
        catch
        {
        }
    }

    private static void DisableFocusRecursive(Android.Views.View? view)
    {
        if (view is null)
            return;

        view.Focusable = false;
        view.FocusableInTouchMode = false;
        if (view is Android.Views.ViewGroup group)
        {
            group.DescendantFocusability = Android.Views.DescendantFocusability.BlockDescendants;
            for (var i = 0; i < group.ChildCount; i++)
                DisableFocusRecursive(group.GetChildAt(i));
        }
    }


    private sealed class VideoFocusBounceListener(BlazorPage page)
        : Java.Lang.Object, Android.Views.ViewTreeObserver.IOnGlobalFocusChangeListener
    {
        public void OnGlobalFocusChanged(Android.Views.View? oldFocus, Android.Views.View? newFocus)
            => page.OnVideoGlobalFocusChanged(oldFocus, newFocus);
    }

    private void AttachExoPlaybackBridge(IPlayer? player)
    {
        player = UnwrapPlayer(player);
        if (player is not IExoPlayer exo)
            return;

        var platformView = NativePlayer.Handler?.PlatformView as Android.Views.View;
        var playerView = platformView is null ? null : FindPlayerView(platformView);

        _exoPlaybackBridge ??= new ExoPlaybackBridge();
        _exoPlaybackBridge.FirstFrameRendered = () =>
        {
            TryApplyHdmiAutoFrameRate();
            MainThread.BeginInvokeOnMainThread(OnNativeVideoFirstFrame);
        };
        _exoPlaybackBridge.TracksChanged = () => MainThread.BeginInvokeOnMainThread(() =>
        {
            ApplySelectedTrackOverrides();
            ApplyAndroidHlsRendition();
            TryApplyHdmiAutoFrameRate();
        });
        _exoPlaybackBridge.PositionHeard = OnExoPositionHeard;
        _exoPlaybackBridge.DurationHeard = OnExoDurationHeard;
        _exoPlaybackBridge.PlaybackStateHeard = OnExoPlaybackStateHeard;
        _exoPlaybackBridge.PlaybackErrorHeard = OnExoPlaybackErrorHeard;
        _exoPlaybackBridge.BufferedHeard = OnExoBufferedHeard;
        _exoPlaybackBridge.Attach(exo, playerView);
        AndroidExoPlaybackStats.Attach(exo);
        TryPublishExoTimelineFromPlayer(exo);
        ApplySelectedTrackOverrides();
        TryApplyHdmiAutoFrameRate();
    }

    private void TryApplyHdmiAutoFrameRate()
    {
        if (!_playerService.IsVisible)
            return;

        var manufacturer = global::Android.OS.Build.Manufacturer ?? "";
        var model = global::Android.OS.Build.Model ?? "";
        var mode = AndroidDisplayAfr.ResolveMode();
        if (!AndroidExoPlaybackPolicy.ShouldApplyHdmiAutoFrameRate(
                mode,
                AndroidExoHlsTuning.IsAndroidTelevision(),
                manufacturer,
                model))
        {
            AndroidDisplayAfr.Restore();
            return;
        }

        var fps = _playerService.Source?.SourceFrameRate ?? 0f;
        var player = UnwrapPlayer(GetPlayer(NativePlayer));
        var exo = player as IExoPlayer;
        if (fps <= 1f && exo is not null)
            fps = AndroidExoPlaybackStats.TryReadFrameRate(exo);
        if (fps <= 1f)
            return;

        NativeVideoDebug.Log(
            "HdmiAfr mode=" + HdmiAutoFrameRatePolicy.Persist(mode)
            + " fps=" + fps.ToString("F3"));
        AndroidDisplayAfr.Apply(
            fps,
            _playerService.Source?.SourceVideoWidth ?? 0,
            _playerService.Source?.SourceVideoHeight ?? 0,
            AndroidExoPlaybackPolicy.ShouldPreferContentHdmiResolution(mode));
    }

    private void OnExoDurationHeard(double seconds)
    {
        if (!_playerService.IsVisible || seconds <= 0)
            return;

        if (Math.Abs(seconds - _playerService.Duration) > 0.5)
            _playerService.Duration = seconds;

        _androidPendingSeekNudge?.Invoke();
    }

    private void TryPublishExoTimelineFromPlayer(IExoPlayer exo)
    {
        try
        {
            var durMs = exo.Duration;
            if (durMs > 0 && durMs < 864_000_000_000L)
                OnExoDurationHeard(durMs / 1000.0);

            var posMs = exo.CurrentPosition;
            if (posMs > 0)
                OnExoPositionHeard(posMs / 1000.0);

            var bufferedMs = exo.BufferedPosition;
            if (bufferedMs > 0)
                OnExoBufferedHeard(bufferedMs / 1000.0);
        }
        catch
        {
        }
    }

    private void OnExoBufferedHeard(double seconds)
    {
        if (!_playerService.IsVisible || seconds < 0)
            return;

        _playerService.BufferedTime = seconds;
    }

    private void OnExoPositionHeard(double seconds)
    {
        if (!_playerService.IsVisible || seconds <= 0)
            return;

        if (_chainedSeekTargetSeconds is double chained
            && (DateTime.UtcNow - _chainedSeekUtc).TotalMilliseconds < 900
            && Math.Abs(seconds - chained) > 2)
        {
            return;
        }

        _playerService.CurrentTime = seconds;
    }

    private void OnExoPlaybackStateHeard(int exoState, bool playWhenReady, bool isPlaying)
    {
        if (!_playerService.IsVisible)
        {
            // Stop posts a late idle event that paints exo_edit_mode_logo after the close hide.
            if (exoState is ExoPlaybackStateMapping.StateIdle or ExoPlaybackStateMapping.StateEnded)
                SuppressAndroidPlayerViewPlaceholder();
            return;
        }

        if (exoState != ExoPlaybackStateMapping.StateIdle)
            _suppressExoIdleUntilPrepared = false;
        else if (_suppressExoIdleUntilPrepared)
            return;

        if (exoState == ExoPlaybackStateMapping.StateEnded
            && (_openingNativeSource || _suppressExoEndedUntilReady))
        {
            return;
        }

        if (exoState == ExoPlaybackStateMapping.StateReady)
        {
            _suppressExoEndedUntilReady = false;
            ApplyAndroidHlsRendition();
        }

        var mapped = ExoPlaybackStateMapping.Map(exoState, playWhenReady, isPlaying);
        mapped = NativeVideoPlaybackEnd.PromoteIfMediaEnded(
            mapped,
            engineIsPlaying: isPlaying,
            isOpeningSource: _openingNativeSource || _suppressExoEndedUntilReady,
            isVisible: _playerService.IsVisible,
            durationSeconds: _playerService.Duration > 0
                ? _playerService.Duration
                : GetExoPlaybackDurationSeconds(),
            positionSeconds: GetExoPlaybackPositionSeconds());
        _playerService.PlaybackState = mapped;
        NativeVideoDebug.Log(
            "ExoState mapped=" + mapped
            + " exo=" + exoState
            + " playWhenReady=" + playWhenReady
            + " isPlaying=" + isPlaying
            + " pos=" + GetExoPlaybackPositionSeconds().ToString("F2")
            + "s visible=" + _playerService.IsVisible
            + " pending=" + (_playerService.Source?.PendingSeekTime?.ToString("F1") ?? "null"));

        if (MauiNativeVideoChrome.IsEnabled)
        {
            if (mapped == Server.Domain.Enums.PlaybackState.Playing)
            {
                var pending = _playerService.Source?.PendingSeekTime;
                var pos = GetExoPlaybackPositionSeconds();
                if (pending is double resumeAt && resumeAt > 1 && pos < resumeAt - 2)
                    _nativeOverlay?.SetLoadingVeil(true);
            }
            else if (mapped is Server.Domain.Enums.PlaybackState.Buffering
                or Server.Domain.Enums.PlaybackState.Idle)
            {
                var pos = GetExoPlaybackPositionSeconds();
                if (pos <= 1)
                    _nativeOverlay?.SetLoadingVeil(true);
            }
        }

        _androidPendingSeekNudge?.Invoke();
    }

    private void OnExoPlaybackErrorHeard(string detail)
    {
        HandleNativeVideoMediaFailed(detail);
    }

    private void ApplyAndroidHlsAvSyncSettings(IPlayer? player)
    {
        TryApplySeekParameters(player, useExact: ShouldUseExactAndroidSeek());
        TryDisableSkipSilence(player);
    }

    /// <summary>
    /// Remux Original HLS is open-GOP (IDR at t=0, CRA elsewhere). PREVIOUS_SYNC walks
    /// video back to the last real sync while independent AAC audio seeks, which freezes
    /// the last frame. Encode playlists advertise INDEPENDENT-SEGMENTS and need the snap.
    /// </summary>
    private bool ShouldUseExactAndroidSeek()
    {
        var source = _playerService.Source;
        var isHls = StreamingSourceKind.IsHls(source?.MimeType, source?.Url);
        return isHls && (_playerService.SelectedQuality?.IsOriginal ?? true);
    }

    private static void TryDisableSkipSilence(IPlayer? player)
    {
        try
        {
            player = UnwrapPlayer(player);
            if (player is IExoPlayer exo)
                exo.SkipSilenceEnabled = false;
        }
        catch
        {
        }
    }

    private static bool TryApplySeekParameters(IPlayer? player, bool useExact)
    {
        try
        {
            player = UnwrapPlayer(player);
            if (player is null)
                return false;

            var fieldName = useExact ? "EXACT" : "PREVIOUS_SYNC";
            var fallback = useExact ? SeekParameters.Exact : SeekParameters.PreviousSync;

            // Prefer JNI setSeekParameters on the concrete Java type. Assigning
            // IExoPlayer.SeekParameters on IExoPlayerInvoker can report success without
            // updating ExoPlayerImpl (wrong snap -> frozen TextureView + live audio).
            if (player is Java.Lang.Object javaObj)
            {
                var seekParamsClass = Java.Lang.Class.ForName("androidx.media3.exoplayer.SeekParameters");
                if (seekParamsClass is not null)
                {
                    var chosen = seekParamsClass.GetField(fieldName)?.Get(null)
                        ?? seekParamsClass.GetDeclaredField(fieldName)?.Get(null);
                    if (chosen is not null)
                    {
                        for (var cls = javaObj.Class; cls is not null; cls = cls.Superclass)
                        {
                            Java.Lang.Reflect.Method? method = null;
                            try
                            {
                                method = cls.GetMethod("setSeekParameters", seekParamsClass);
                            }
                            catch (Java.Lang.NoSuchMethodException)
                            {
                            }

                            if (method is null)
                            {
                                try
                                {
                                    method = cls.GetDeclaredMethod("setSeekParameters", seekParamsClass);
                                }
                                catch (Java.Lang.NoSuchMethodException)
                                {
                                }
                            }

                            if (method is null)
                                continue;

                            method.Accessible = true;
                            method.Invoke(javaObj, chosen);
                            return true;
                        }
                    }
                }
            }

            if (player is IExoPlayer exo)
            {
                exo.SeekParameters = fallback;
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    /// <summary>
    /// Enriches MediaFailed with ExoPlayer error code and HTTP response details when available.
    /// ERROR_CODE_IO_UNSPECIFIED (2000) alone is not enough - ResponseCode distinguishes 401 vs 404.
    /// DataSpecUri identifies which playlist/segment URL failed when the exception carries it.
    /// </summary>
    private string FormatAndroidPlayerErrorDetail()
    {
        try
        {
            var player = GetPlayer(NativePlayer);
            if (player?.PlayerError is not { } error)
                return string.Empty;

            var codeName = PlaybackException.GetErrorCodeName(error.ErrorCode) ?? "(unknown)";
            var detail =
                " PlayerErrorCode="
                + error.ErrorCode
                + " PlayerErrorCodeName="
                + codeName
                + " PlayerErrorMessage="
                + (error.Message ?? "(null)");

            // Parser failures (e.g. Top bit not zero) wrap IllegalStateException without DataSpec.
            // MediaItem URI is the playlist; still useful when segment DataSpec is absent.
            if (TryGetMediaItemUri(player.CurrentMediaItem, out var mediaItemUri)
                && !string.IsNullOrEmpty(mediaItemUri))
            {
                detail += " MediaItemUri=" + RedactUrl(mediaItemUri);
            }

            Java.Lang.Throwable? cause = error.Cause;
            var depth = 0;
            var sawDataSpecUri = false;
            while (cause is not null && depth < 8)
            {
                detail +=
                    " Cause["
                    + depth
                    + "]="
                    + cause.GetType().Name
                    + ": "
                    + (cause.Message ?? "(null)");

                // Xamarin bindings flatten Java nested types (HttpDataSource$InvalidResponseCodeException).
                if (cause is HttpDataSourceInvalidResponseCodeException invalidResponse)
                {
                    detail += " ResponseCode=" + invalidResponse.ResponseCode;
                    var dataSpecUri = invalidResponse.DataSpec?.Uri?.ToString();
                    if (!string.IsNullOrEmpty(dataSpecUri))
                    {
                        detail += " DataSpecUri=" + RedactUrl(dataSpecUri);
                        sawDataSpecUri = true;
                    }
                }
                else if (cause is HttpDataSourceHttpDataSourceException httpEx)
                {
                    var dataSpecUri = httpEx.DataSpec?.Uri?.ToString();
                    if (!string.IsNullOrEmpty(dataSpecUri))
                    {
                        detail += " DataSpecUri=" + RedactUrl(dataSpecUri);
                        sawDataSpecUri = true;
                    }
                }
                else if (!sawDataSpecUri
                    && TryGetDataSpecUriFromCause(cause, out var reflectedUri)
                    && !string.IsNullOrEmpty(reflectedUri))
                {
                    detail += " DataSpecUri=" + RedactUrl(reflectedUri);
                    sawDataSpecUri = true;
                }

                cause = cause.Cause;
                depth++;
            }

            if (!sawDataSpecUri)
                detail += " DataSpecUri=(none-parser-or-non-http)";

            return detail;
        }
        catch (Exception ex)
        {
            return " PlayerErrorDetailFailed=" + ex.Message;
        }
    }

    /// <summary>
    /// Parser/load failures after HTTP 200 often wrap IllegalStateException without a typed
    /// HttpDataSourceException. Read its public Java field dataSpec through JNI (no .NET reflection,
    /// so it holds under NativeAOT).
    /// </summary>
    private static bool TryGetDataSpecUriFromCause(Java.Lang.Throwable cause, out string? uri)
    {
        uri = null;
        try
        {
            if (ReadJavaField(cause.JavaCast<Java.Lang.Object>(), "dataSpec") is { } spec)
            {
                uri = spec.JavaCast<DataSpec>().Uri?.ToString();
                return !string.IsNullOrEmpty(uri);
            }
        }
        catch
        {
            // Best-effort diagnostics only.
        }

        return false;
    }

    /// <summary>
    /// Xamarin Media3 bindings expose LocalConfiguration as a nested type name that shadows the
    /// instance field, so read the Java field localConfiguration through JNI.
    /// </summary>
    private static bool TryGetMediaItemUri(MediaItem? mediaItem, out string? uri)
    {
        uri = null;
        if (mediaItem is null)
            return false;

        try
        {
            var localConfig = ReadJavaField(mediaItem, "localConfiguration");
            if (localConfig is null)
                return false;

            uri = localConfig.JavaCast<MediaItem.LocalConfiguration>().Uri?.ToString();
            return !string.IsNullOrEmpty(uri);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>A public instance field of a Java object, found through its class.</summary>
    private static Java.Lang.Object? ReadJavaField(Java.Lang.Object target, string name)
    {
        for (var cls = target.Class; cls is not null; cls = cls.Superclass)
        {
            try
            {
                return cls.GetField(name).Get(target);
            }
            catch (Java.Lang.NoSuchFieldException)
            {
            }
        }

        return null;
    }

    private static readonly global::Android.Graphics.Color AndroidBrandShell =
        global::Android.Graphics.Color.Rgb(13, 9, 7);

    /// <summary>
    /// WebView sits above MediaElement. Opaque black covers the TV white clear while HLS loads.
    /// True TRANSPARENT is required for TextureView frames to show through; Color.Argb(1,0,0,0)
    /// blocks video on some TV GPUs (black picture / audio-only).
    /// Important: SetBackgroundResource(0) / Background=null clear any ColorDrawable - only use
    /// those when intentionally see-through, never after painting opaque black.
    /// </summary>
    private void ApplyAndroidWebViewShell(bool seeThroughForVideo)
    {
        if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView platformView)
            return;

        if (seeThroughForVideo)
        {
            ApplyAndroidWebViewBackground(platformView, global::Android.Graphics.Color.Transparent, clearDrawable: true);
            blazorWebView.BackgroundColor = Colors.Transparent;
        }
        else
        {
            // Keep the ColorDrawable - do not null it or TV clears white over MediaElement.
            ApplyAndroidWebViewBackground(platformView, global::Android.Graphics.Color.Black, clearDrawable: false);
            blazorWebView.BackgroundColor = Colors.Black;
        }
    }

    private void ApplyAndroidWebViewShellBrand()
    {
        if (blazorWebView.Handler?.PlatformView is not global::Android.Webkit.WebView platformView)
            return;

        ApplyAndroidWebViewBackground(platformView, AndroidBrandShell, clearDrawable: false);
        blazorWebView.BackgroundColor = Color.FromRgb(13, 9, 7);
    }

    private static void ApplyAndroidWebViewBackground(
        global::Android.Webkit.WebView platformView,
        global::Android.Graphics.Color color,
        bool clearDrawable)
    {
        platformView.SetBackgroundColor(color);
        if (clearDrawable)
        {
            platformView.SetBackgroundResource(0);
            platformView.Background = null;
        }

        if (platformView.Parent is Android.Views.View parentView)
        {
            parentView.SetBackgroundColor(color);
            if (clearDrawable)
            {
                parentView.SetBackgroundResource(0);
                parentView.Background = null;
            }
        }
    }

    /// <summary>
    /// Escape/Stop can leave body.native-player-active set while MediaElement is already gone,
    /// which hides all WebView chrome (visibility:hidden) and looks like a dead black screen.
    /// </summary>
    private void ClearNativePlayerActiveShell()
    {
        // Must not depend on the Blazor dispatcher - it can be stalled after scrub/seek, which
        // leaves body.native-player-active set and looks like a dead black screen.
        if (TryEvaluateWebViewJs(
                "try{"
                + "if(window.blankK7VideoSurfaces)blankK7VideoSurfaces();"
                + "document.querySelectorAll('.video-container,.video-js,.vjs-error-display,.vjs-modal-dialog,.vjs-poster,video')"
                + ".forEach(function(n){n.style.display='none';n.style.visibility='hidden';n.style.background='#0d0907';});"
                + "if(window.K7&&K7.setNativePlayerActive)K7.setNativePlayerActive(false,false);"
                + "}catch(e){}"))
        {
            return;
        }

        _ = blazorWebView.TryDispatchAsync(async sp =>
        {
            try
            {
                var js = sp.GetRequiredService<IJSRuntime>();
                await js.InvokeVoidAsync("K7.setNativePlayerActive", false, false);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
            {
            }
        });
    }


    private static IPlayer? GetPlayer(MediaElement mediaElement)
    {
        var platformView = mediaElement.Handler?.PlatformView as Android.Views.View;
        if (platformView is null)
            return null;

        var playerView = FindPlayerView(platformView);
        if (playerView is null)
            return null;

        return playerView.Player;
    }

    private static AndroidX.Media3.UI.PlayerView? FindPlayerView(Android.Views.View view)
    {
        if (view is AndroidX.Media3.UI.PlayerView pv)
            return pv;

        if (view is Android.Views.ViewGroup vg)
        {
            for (var i = 0; i < vg.ChildCount; i++)
            {
                var child = vg.GetChildAt(i);
                if (child is null) continue;
                var result = FindPlayerView(child);
                if (result is not null) return result;
            }
        }

        return null;
    }



    private void OnSwitchAudioTrack(string trackName)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (UnwrapPlayer(GetPlayer(NativePlayer)) is IExoPlayer capabilityExo)
                RefreshExoCapabilityReselection(capabilityExo);

            var player = GetPlayer(NativePlayer);
            if (player is null)
                return;

            var tracks = player.CurrentTracks;
            if (tracks?.Groups is null || tracks.Groups.Size() == 0)
                return;

            for (var i = 0; i < tracks.Groups.Size(); i++)
            {
                var group = (Tracks.Group)tracks.Groups.Get(i)!;
                if (group.Type != C.TrackTypeAudio)
                    continue;

                for (var j = 0; j < group.Length; j++)
                {
                    var format = group.GetTrackFormat(j);
                    if (string.Equals(format?.Label, trackName, StringComparison.OrdinalIgnoreCase)
                        || format?.Language == trackName)
                    {
                        SelectAudioOverride(player, group, j);
                        return;
                    }
                }
            }

            // Direct / HLS: trackName is often audio-{fileStreamIndex}
            if (trackName.StartsWith("audio-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(trackName.AsSpan(6), out var fileStreamIndex))
            {
                var ordered = _playerService.AudioTracks.OrderBy(t => t.Index).ToList();
                var catalog = ordered.FirstOrDefault(t => t.Index == fileStreamIndex);
                var ordinal = ordered.FindIndex(t => t.Index == fileStreamIndex);
                if (ordinal < 0)
                    return;

                // Prefer language / label match (HLS EXT-X-MEDIA order can differ from file index).
                if (catalog is not null)
                {
                    for (var i = 0; i < tracks.Groups.Size(); i++)
                    {
                        var group = (Tracks.Group)tracks.Groups.Get(i)!;
                        if (group.Type != C.TrackTypeAudio)
                            continue;

                        for (var j = 0; j < group.Length; j++)
                        {
                            var format = group.GetTrackFormat(j);
                            if (format is null)
                                continue;

                            if (!string.IsNullOrEmpty(catalog.Language)
                                && string.Equals(
                                    format.Language, catalog.Language, StringComparison.OrdinalIgnoreCase))
                            {
                                SelectAudioOverride(player, group, j);
                                return;
                            }

                            if (!string.IsNullOrEmpty(catalog.Name)
                                && !string.IsNullOrEmpty(format.Label)
                                && format.Label.Contains(catalog.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                SelectAudioOverride(player, group, j);
                                return;
                            }
                        }
                    }
                }

                var audioGroupOrder = 0;
                for (var i = 0; i < tracks.Groups.Size(); i++)
                {
                    var group = (Tracks.Group)tracks.Groups.Get(i)!;
                    if (group.Type != C.TrackTypeAudio)
                        continue;
                    if (audioGroupOrder == ordinal)
                    {
                        SelectAudioOverride(player, group, 0);
                        return;
                    }

                    audioGroupOrder++;
                }
            }
        });
    }

    private void ApplyAndroidRenditionLock(VideoQualityOption? quality)
    {
        K7HlsRenditionDirector.Use(quality);

        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return;

            var auto = quality is null || quality.IsAuto;
            if (auto
                || !TryResolveAndroidVideoTarget(
                    exo,
                    quality!,
                    out var trackGroup,
                    out var trackIndex,
                    out var insideAdaptive,
                    out var alreadySelected))
            {
                if (_androidRenditionPinned)
                {
                    ClearAndroidVideoOverride(exo);
                    _androidRenditionPinned = false;
                }

                return;
            }

            // Same group as the adaptive selection: the custom selection switches on the next segment.
            if (insideAdaptive)
            {
                if (_androidRenditionPinned)
                {
                    ClearAndroidVideoOverride(exo);
                    _androidRenditionPinned = false;
                    NativeVideoDebug.Log("HlsRendition clear override");
                }

                return;
            }

            if (alreadySelected || trackGroup is null)
                return;

            var updated = exo.TrackSelectionParameters?
                .BuildUpon()?
                .SetOverrideForType(new TrackSelectionOverride(trackGroup, trackIndex))?
                .Build();
            if (updated is null)
                return;

            exo.TrackSelectionParameters = updated;
            _androidRenditionPinned = true;
            NativeVideoDebug.Log("HlsRendition override index=" + trackIndex);
        }
        catch
        {
        }
    }

    private static bool TryResolveAndroidVideoTarget(
        IExoPlayer exo,
        VideoQualityOption quality,
        out TrackGroup? trackGroup,
        out int trackIndex,
        out bool insideAdaptive,
        out bool alreadySelected)
    {
        trackGroup = null;
        trackIndex = 0;
        insideAdaptive = false;
        alreadySelected = false;

        var tracks = exo.CurrentTracks;
        if (tracks?.Groups is null)
            return false;

        var entries = new List<(TrackGroup Group, int Index, HlsVideoTrackChoice Choice, bool Selected)>();
        TrackGroup? adaptiveGroup = null;
        var adaptiveCount = 0;
        for (var i = 0; i < tracks.Groups.Size(); i++)
        {
            var group = (Tracks.Group)tracks.Groups.Get(i)!;
            if (group.Type != C.TrackTypeVideo || group.MediaTrackGroup is null)
                continue;

            var count = 0;
            for (var j = 0; j < group.Length; j++)
            {
                var format = group.GetTrackFormat(j);
                if (format is null)
                    continue;

                entries.Add((
                    group.MediaTrackGroup,
                    j,
                    new HlsVideoTrackChoice(format.Height, format.Bitrate),
                    group.IsTrackSelected(j)));
                count++;
            }

            if (count > adaptiveCount)
            {
                adaptiveCount = count;
                adaptiveGroup = group.MediaTrackGroup;
            }
        }

        if (entries.Count == 0 || adaptiveGroup is null)
            return false;

        var choices = new HlsVideoTrackChoice[entries.Count];
        for (var i = 0; i < entries.Count; i++)
            choices[i] = entries[i].Choice;

        var pick = HlsRenditionPicker.PickIndex(choices, quality);
        if ((uint)pick >= (uint)entries.Count)
            return false;

        var winner = entries[pick];
        trackGroup = winner.Group;
        trackIndex = winner.Index;
        alreadySelected = winner.Selected;
        insideAdaptive = adaptiveCount >= 2
            && K7HlsRenditionDirector.VideoSelectionWrapped
            && winner.Group.Handle == adaptiveGroup.Handle;
        return true;
    }

    private static void ClearAndroidVideoOverride(IExoPlayer exo)
    {
        var updated = exo.TrackSelectionParameters?
            .BuildUpon()?
            .ClearOverridesOfType(C.TrackTypeVideo)?
            .Build();
        if (updated is not null)
            exo.TrackSelectionParameters = updated;
    }

    private void ApplyAndroidHlsRendition()
    {
        try
        {
            var player = UnwrapPlayer(GetPlayer(NativePlayer));
            if (player is not IExoPlayer exo)
                return;

            var tracks = exo.CurrentTracks;
            if (tracks?.Groups is null)
                return;

            var videoTracks = 0;
            for (var i = 0; i < tracks.Groups.Size(); i++)
            {
                var group = (Tracks.Group)tracks.Groups.Get(i)!;
                if (group.Type != C.TrackTypeVideo)
                    continue;

                for (var j = 0; j < group.Length; j++)
                {
                    if (group.GetTrackFormat(j) is not null)
                        videoTracks++;
                }
            }

            if (videoTracks == 0)
                return;

            _playerService.NotifyHlsLadder(videoTracks);
            K7HlsRenditionDirector.Use(_playerService.SelectedQuality);
        }
        catch
        {
        }
    }

    private static void SelectAudioOverride(IPlayer player, Tracks.Group group, int trackIndex)
    {
        var newParams = player.TrackSelectionParameters!
            .BuildUpon()!
            .SetOverrideForType(new TrackSelectionOverride(group.MediaTrackGroup, trackIndex))!
            .Build();
        player.TrackSelectionParameters = newParams;
        NativeVideoDebug.Log(
            "SelectAudioTrack idx=" + trackIndex + " groupLen=" + group.Length);
    }

    private void OnSwitchSubtitleTrack(string? slug)
    {
        MainThread.BeginInvokeOnMainThread(() => BeginAndroidSubtitleSelection(slug));
    }

    private AndroidExoTrackOverridePolicy.SubtitleBind BeginAndroidSubtitleSelection(string? slug)
    {
        // Drop any warm still pending from a previous selection.
        _androidSubtitleWarmCts?.Cancel();
        _androidSubtitleWarmCts = null;

        if (slug is null)
            return TrySwitchSubtitleTrack(null, attempt: 0);

        // Direct play exposes embedded text tracks - select immediately, no server VTT.
        var isHls = _playerService.Source?.MimeType?.Contains(
            "mpegurl", StringComparison.OrdinalIgnoreCase) == true;
        var fileId = _playerService.Source?.IndexedFileId;
        if (!isHls || fileId is null || !int.TryParse(slug.AsSpan(4), out var trackIndex))
            return TrySwitchSubtitleTrack(slug, attempt: 0);

        // HLS: keep text disabled so audio/video start now. Warm the sidecar VTT in the
        // background, then select the Exo text rendition only once the server can serve it.
        // The selected rendition never hits a 503, so playback is never stalled by ffmpeg.
        TrySwitchSubtitleTrack(null, attempt: 0);
        var cts = new CancellationTokenSource();
        _androidSubtitleWarmCts = cts;
        _ = WarmAndroidHlsSubtitleThenSelectAsync(fileId.Value, trackIndex, slug, cts);
        return AndroidExoTrackOverridePolicy.SubtitleBind.Deferred;
    }

    private async Task WarmAndroidHlsSubtitleThenSelectAsync(
        Guid fileId,
        int trackIndex,
        string slug,
        CancellationTokenSource cts)
    {
        // 503 means ffmpeg is still extracting the VTT from the whole file (minutes on a large
        // remux). Poll on the shared schedule, bounded by elapsed time, and retry transient
        // network errors the same way: a fixed 40 attempts used to give up silently and left
        // the selected track off until the user toggled it.
        // The playback position goes with each poll: the server then answers 200 as soon as
        // the cues around it are extracted, and serves the HLS subtitle segments of that
        // range, well before the whole track is ready.
        var started = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                cts.Token.ThrowIfCancellationRequested();
                var uri = _k7ServerService.GetAbsoluteUri(
                    GetIndexedFileSubtitleVttQueryUriBuilder.Build(fileId, trackIndex, _playerService.CurrentTime));
                if (uri is null)
                    return;

                try
                {
                    using var response = await _k7ServerService.HttpClient.GetAsync(uri, cts.Token);
                    var status = (int)response.StatusCode;
                    if (response.IsSuccessStatusCode)
                    {
                        // VTT ready (complete, or partial around the position): enabling the
                        // rendition now loads 200 segments.
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            if (!ReferenceEquals(_androidSubtitleWarmCts, cts))
                                return;
                            NativeVideoDebug.Log("WarmHlsSubtitle ready track=" + trackIndex);
                            TrySwitchSubtitleTrack(slug, attempt: 0);
                        });
                        return;
                    }

                    if (!SubtitleVttRetryPolicy.IsExtractionInProgress(status))
                    {
                        NativeVideoDebug.Log("WarmHlsSubtitle fail status=" + status + " track=" + trackIndex);
                        return;
                    }
                }
                catch (HttpRequestException ex)
                {
                    NativeVideoDebug.Log("WarmHlsSubtitle error " + ex.GetType().Name + " attempt=" + attempt);
                }

                if (SubtitleVttRetryPolicy.ShouldGiveUp(started.Elapsed))
                {
                    NativeVideoDebug.Log(
                        "WarmHlsSubtitle gave up track=" + trackIndex
                        + " after " + started.Elapsed.TotalSeconds.ToString("F0") + "s");
                    return;
                }

                await Task.Delay(SubtitleVttRetryPolicy.DelayBeforeRetry(attempt), cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private AndroidExoTrackOverridePolicy.SubtitleBind TrySwitchSubtitleTrack(string? slug, int attempt)
    {
        var player = GetPlayer(NativePlayer);
        if (player is null)
            return AndroidExoTrackOverridePolicy.SubtitleBind.Pending;

        if (slug is null)
        {
            var disableParams = player.TrackSelectionParameters!
                .BuildUpon()!
                .ClearOverridesOfType(C.TrackTypeText)!
                .SetTrackTypeDisabled(C.TrackTypeText, true)!
                .Build();
            player.TrackSelectionParameters = disableParams;
            NativeVideoDebug.Log("SelectTextTrack off");
            return AndroidExoTrackOverridePolicy.SubtitleBind.Cleared;
        }

        // setMediaSource updates the playlist before the new groups exist. Selecting now
        // would stick an override on the previous episode and the next onTracksChanged
        // would be ignored once the URL lock was taken.
        if (!TracksBelongToCurrentSource(player))
        {
            ScheduleSubtitleRetry(slug, attempt, "wait media item");
            return AndroidExoTrackOverridePolicy.SubtitleBind.Pending;
        }

        if (!TryFindTextTrack(player, slug, out var group, out var trackIndex) || group is null)
        {
            var tracks = player.CurrentTracks;
            var waiting = tracks?.Groups is null || tracks.Groups.Size() == 0;
            ScheduleSubtitleRetry(slug, attempt, waiting ? "wait tracks" : "no match");
            return AndroidExoTrackOverridePolicy.SubtitleBind.Pending;
        }

        SelectTextTrack(player, group, trackIndex);
        return AndroidExoTrackOverridePolicy.SubtitleBind.Applied;
    }

    private void ScheduleSubtitleRetry(string slug, int attempt, string reason)
    {
        if (attempt >= 5 || NativePlayer.Handler?.PlatformView is not Android.Views.View view)
        {
            NativeVideoDebug.Log("SelectTextTrack abort " + reason + " slug=" + slug);
            return;
        }

        NativeVideoDebug.Log("SelectTextTrack retry " + reason + " attempt=" + attempt);
        view.PostDelayed(() => TrySwitchSubtitleTrack(slug, attempt + 1), 250);
    }

    private bool TracksBelongToCurrentSource(IPlayer player)
    {
        var url = _playerService.Source?.Url;
        if (string.IsNullOrEmpty(url))
            return false;

        if (!TryGetMediaItemUri(player.CurrentMediaItem, out var mediaUri))
            return true;

        return AndroidExoTrackOverridePolicy.MediaItemMatchesSource(mediaUri, url);
    }

    private bool TryFindTextTrack(IPlayer player, string slug, out Tracks.Group? group, out int trackIndex)
    {
        group = null;
        trackIndex = 0;
        var tracks = player.CurrentTracks;
        if (tracks?.Groups is null || tracks.Groups.Size() == 0)
            return false;

        // Each HLS #EXT-X-MEDIA:TYPE=SUBTITLES creates its own TrackGroup with 1 track.
        var textGroupIndex = 0;
        int? targetTextGroupOrder = null;
        if (int.TryParse(slug.AsSpan(4), out var fileStreamIndex))
        {
            var subtitleTracks = _playerService.SubtitleTracks;
            for (var idx = 0; idx < subtitleTracks.Count; idx++)
            {
                if (subtitleTracks[idx].Index == fileStreamIndex)
                {
                    targetTextGroupOrder = idx;
                    break;
                }
            }
        }

        for (var i = 0; i < tracks.Groups.Size(); i++)
        {
            var candidate = (Tracks.Group)tracks.Groups.Get(i)!;
            if (candidate.Type != C.TrackTypeText)
                continue;

            for (var j = 0; j < candidate.Length; j++)
            {
                var format = candidate.GetTrackFormat(j);
                if (format?.Label == slug || format?.Id == slug)
                {
                    group = candidate;
                    trackIndex = j;
                    return true;
                }
            }

            if (targetTextGroupOrder == textGroupIndex)
            {
                group = candidate;
                trackIndex = 0;
                return true;
            }

            textGroupIndex++;
        }

        return false;
    }

    private static void TryDisableAndroidTextTrack(IPlayer player)
    {
        try
        {
            player.TrackSelectionParameters = player.TrackSelectionParameters!
                .BuildUpon()!
                .ClearOverridesOfType(C.TrackTypeText)!
                .SetTrackTypeDisabled(C.TrackTypeText, true)!
                .Build();
        }
        catch
        {
        }
    }

    private static void SelectTextTrack(IPlayer player, Tracks.Group group, int trackIdx)
    {
        var newParams = player.TrackSelectionParameters!
            .BuildUpon()!
            .ClearOverridesOfType(C.TrackTypeText)!
            .SetTrackTypeDisabled(C.TrackTypeText, false)!
            .SetOverrideForType(new TrackSelectionOverride(group.MediaTrackGroup, trackIdx))!
            .Build();

        player.TrackSelectionParameters = newParams;
        NativeVideoDebug.Log("SelectTextTrack idx=" + trackIdx + " groupLen=" + group.Length);
    }

    private static void SetImmersiveMode(Android.App.Activity activity)
    {
        var window = activity.Window;
        if (window is null) return;

#pragma warning disable CA1422, CS0618
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            window.SetDecorFitsSystemWindows(false);
            var controller = window.InsetsController;
            if (controller is not null)
            {
                controller.Hide(Android.Views.WindowInsets.Type.StatusBars()
                    | Android.Views.WindowInsets.Type.NavigationBars());
                controller.SystemBarsBehavior =
                    (int)Android.Views.WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            }
        }

        window.SetStatusBarColor(Android.Graphics.Color.Transparent);
        window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
        window.AddFlags(Android.Views.WindowManagerFlags.Fullscreen);
        window.AddFlags(Android.Views.WindowManagerFlags.LayoutNoLimits);

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            window.Attributes!.LayoutInDisplayCutoutMode =
                Android.Views.LayoutInDisplayCutoutMode.ShortEdges;
        }

        window.DecorView.SystemUiFlags =
            Android.Views.SystemUiFlags.Fullscreen
            | Android.Views.SystemUiFlags.HideNavigation
            | Android.Views.SystemUiFlags.ImmersiveSticky
            | Android.Views.SystemUiFlags.LayoutFullscreen
            | Android.Views.SystemUiFlags.LayoutHideNavigation
            | Android.Views.SystemUiFlags.LayoutStable;
#pragma warning restore CA1422, CS0618
    }

    private static void SetLandscapeOrientationPlatform()
    {
        var activity = Platform.CurrentActivity;
        if (activity is not null)
        {
            activity.RequestedOrientation = Android.Content.PM.ScreenOrientation.SensorLandscape;
            SetImmersiveMode(activity);
        }
    }

    private static void RestoreOrientationPlatform()
    {
        var activity = Platform.CurrentActivity;
        if (activity is null) return;

        activity.RequestedOrientation = Android.Content.PM.ScreenOrientation.Unspecified;

        var window = activity.Window;
        if (window is null) return;

#pragma warning disable CA1422, CS0618
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            window.SetDecorFitsSystemWindows(false);
            var controller = window.InsetsController;
            controller?.Show(Android.Views.WindowInsets.Type.StatusBars()
                | Android.Views.WindowInsets.Type.NavigationBars());
        }

        window.ClearFlags(Android.Views.WindowManagerFlags.Fullscreen);
        window.ClearFlags(Android.Views.WindowManagerFlags.LayoutNoLimits);

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            window.Attributes!.LayoutInDisplayCutoutMode =
                Android.Views.LayoutInDisplayCutoutMode.Default;
        }

        window.DecorView.SystemUiFlags = Android.Views.SystemUiFlags.Visible;

        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            window.SetStatusBarColor(Android.Graphics.Color.Transparent);
            window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
        }
#pragma warning restore CA1422, CS0618
    }


    private void ScheduleAndroidSubtitleEnsure()
    {
        if (_androidSubtitleEnsureSeenGeneration == _androidSubtitleEnsureGeneration)
            return;

        _androidSubtitleEnsureSeenGeneration = _androidSubtitleEnsureGeneration;
        EnsureAndroidTextTrackSelected("first-frame");

        var generation = _androidSubtitleEnsureGeneration;
        if (NativePlayer.Handler?.PlatformView is not Android.Views.View platformView)
            return;

        platformView.PostDelayed(
            () =>
            {
                if (generation != _androidSubtitleEnsureGeneration)
                    return;
                EnsureAndroidTextTrackSelected("first-frame-delay");
            },
            500);
    }

    private void EnsureAndroidTextTrackSelected(string reason)
    {
        if (!_playerService.IsVisible || string.IsNullOrEmpty(_playerService.Source?.Url))
            return;

        if (_androidSubtitleWarmCts is not null)
            return;

        var url = _playerService.Source.Url;
        var player = GetPlayer(NativePlayer);
        if (player is null)
            return;

        if (TryGetMediaItemUri(player.CurrentMediaItem, out var mediaUri)
            && !AndroidExoTrackOverridePolicy.MediaItemMatchesSource(mediaUri, url))
            return;

        if (IsDesiredTextTrackSelected(player))
            return;

        if (_androidSubtitleEnsureAttempts >= 2)
            return;

        _androidSubtitleEnsureAttempts++;
        NativeVideoDebug.Log(
            "TrackOverride ensure reason=" + reason + " attempt=" + _androidSubtitleEnsureAttempts);
        _directTrackOverrideUrl = null;
        _appliedTrackGroupSignature = null;
        ApplySelectedTrackOverrides();
    }

    private bool IsDesiredTextTrackSelected(IPlayer player)
    {
        var selected = _playerService.SelectedSubtitleTrack;
        if (selected is not { IsTextBased: true })
        {
            if (selected is not null)
                return true;

            return !AnyTextTrackSelected(player);
        }

        if (!TracksBelongToCurrentSource(player))
            return false;

        if (!TryFindTextTrack(player, "sub-" + selected.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), out var group, out var trackIndex)
            || group is null)
            return false;

        try
        {
            return group.IsTrackSelected(trackIndex);
        }
        catch
        {
            return false;
        }
    }

    private static bool AnyTextTrackSelected(IPlayer player)
    {
        var tracks = player.CurrentTracks;
        if (tracks?.Groups is null)
            return false;

        for (var i = 0; i < tracks.Groups.Size(); i++)
        {
            var group = (Tracks.Group)tracks.Groups.Get(i)!;
            if (group.Type != C.TrackTypeText)
                continue;

            for (var j = 0; j < group.Length; j++)
            {
                if (group.IsTrackSelected(j))
                    return true;
            }
        }

        return false;
    }

    private static string? BuildCurrentTrackGroupSignature(IPlayer? player)
    {
        var tracks = player?.CurrentTracks;
        if (tracks?.Groups is null || tracks.Groups.Size() == 0)
            return null;

        var signature = "";
        for (var i = 0; i < tracks.Groups.Size(); i++)
        {
            var group = (Tracks.Group)tracks.Groups.Get(i)!;
            var hash = Java.Lang.JavaSystem.IdentityHashCode(group.MediaTrackGroup);
            signature = string.Concat(
                signature,
                ((int)group.Type).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ":",
                hash.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ";");
        }

        return signature;
    }

    private void ApplySelectedTrackOverrides()
    {
        if (!_playerService.IsVisible || string.IsNullOrEmpty(_playerService.Source?.Url))
            return;

        var url = _playerService.Source.Url;
        var player = GetPlayer(NativePlayer);
        if (player is not null
            && TryGetMediaItemUri(player.CurrentMediaItem, out var mediaUri)
            && !AndroidExoTrackOverridePolicy.MediaItemMatchesSource(mediaUri, url))
        {
            _directTrackOverrideUrl = null;
            _appliedTrackGroupSignature = null;
            NativeVideoDebug.Log("TrackOverride wait media item");
            return;
        }

        var signature = BuildCurrentTrackGroupSignature(player);
        if (!AndroidExoTrackOverridePolicy.ShouldApplyTrackOverrides(
                _directTrackOverrideUrl,
                _appliedTrackGroupSignature,
                url,
                signature))
        {
            if (string.IsNullOrEmpty(signature))
            {
                _directTrackOverrideUrl = null;
                _appliedTrackGroupSignature = null;
            }

            return;
        }

        if (_playerService.SelectedAudioTrack is { } audio)
            OnSwitchAudioTrack($"audio-{audio.Index}");

        var subtitleBind = _playerService.SelectedSubtitleTrack switch
        {
            { IsTextBased: true } sub => BeginAndroidSubtitleSelection(
                "sub-" + sub.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            null => BeginAndroidSubtitleSelection(null),
            _ => AndroidExoTrackOverridePolicy.SubtitleBind.Cleared
        };

        if (!AndroidExoTrackOverridePolicy.ShouldRememberTrackOverride(subtitleBind))
            return;

        _directTrackOverrideUrl = url;
        _appliedTrackGroupSignature = signature;
        NativeVideoDebug.Log("TrackOverride bound " + subtitleBind);
    }

    private void ApplyDirectPlayTrackOverrides() => ApplySelectedTrackOverrides();
}

