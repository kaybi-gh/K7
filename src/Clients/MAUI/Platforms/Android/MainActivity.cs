using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Runtime;
using Android.Views;
using AndroidX.Core.View;
using K7.Clients.MAUI.Platforms.Android;
using K7.Clients.MAUI.Platforms.Android.Services;
using K7.Clients.Shared.Helpers;
using Microsoft.Maui.Platform;

namespace K7.Clients.MAUI;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, ResizeableActivity = true, SupportsPictureInPicture = true, LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Android.Content.Intent.ActionMain], Categories = [Android.Content.Intent.CategoryLeanbackLauncher])]
public class MainActivity : MauiAppCompatActivity
{
    private const int MediaLibraryIdleDelayMs = 2000;
    private static readonly TimeSpan MediaLibraryStartFailsafe = TimeSpan.FromSeconds(30);
    private long _selectDownTime;
    private bool _selectLongPressFired;
    private bool _mediaLibraryStarted;
    private bool _mediaLibraryWarm;
    private CancellationTokenSource? _mediaLibraryStartCts;
    private BroadcastReceiver? _pipReceiver;
    private static int _onCreateDepth;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Only a nested Java onCreate, while this method is still running, returns
        // without super.onCreate. A later relaunch must call through.
        var profiling = IsMibcProfilingLaunch();
        if (profiling && Interlocked.Increment(ref _onCreateDepth) > 1)
        {
            MauiStartupTrace.MarkRepeat("onCreate-reentry");
            Interlocked.Decrement(ref _onCreateDepth);
            return;
        }

        try
        {
        MauiStartupTrace.MarkRepeat("MainActivity.OnCreate-start");
        if (IsMibcProfilingLaunch())
            CreateProfilingMauiActivity();
        else
        {
            // Ignore restored view state. After TV/process death MAUI Blazor paints the
            // last page (often select-profile) with a dead JS circuit: remote and taps
            // do nothing until a force-stop. A clean start matches Restart().
            MauiStartupTrace.MarkRepeat("base.OnCreate-start");
            base.OnCreate(null);
            MauiStartupTrace.MarkRepeat("base.OnCreate-end");
        }
        // Process survived (media service). Drop a window whose destroy threw so it
        // cannot keep receiving the remote under the new select-profile page.
        AndroidBlazorHost.CloseStaleWindows(this);

        // Logo overlay ASAP - before permission prompts / window chrome - so cold
        // start is not a long blank brand color.
        AndroidStartupLottieOverlay.Show(this);

        if (Window is not null)
        {
            WindowCompat.SetDecorFitsSystemWindows(Window, false);

#pragma warning disable CA1422 // Validate platform compatibility
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                Window.SetStatusBarColor(Android.Graphics.Color.Transparent);
                Window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
            }
#pragma warning restore CA1422
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([Android.Manifest.Permission.PostNotifications], requestCode: 0);
        }

        RegisterPipReceiver();

        // Media3/ExoPlayer init and the service's DI graph are heavy. Start the service only
        // after the first Blazor paint plus an idle delay: at StartPageSet it landed on the
        // main thread in the middle of first render (24 s stall and an ANR on TV).
        _mediaLibraryStartCts = new CancellationTokenSource();
        _ = StartMediaLibraryAfterFirstPaintAsync(_mediaLibraryStartCts.Token);
        }
        finally
        {
            if (profiling)
                Interlocked.Decrement(ref _onCreateDepth);
        }
    }

    private static bool IsMibcProfilingLaunch()
    {
        return EnvIsTrue("MAUI_PROFILING_HELPER") || EnvIsTrue("K7_MIBC");
    }

    private static bool EnvIsTrue(string name)
    {
        var value = System.Environment.GetEnvironmentVariable(name);
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private void CreateProfilingMauiActivity()
    {
        // Activity.OnCreate's binding dispatches to this override and returns before
        // Android has seen super.onCreate. The MAUI platform helper does the same on a
        // profiling launch. Call the AndroidX method itself so invokespecial walks
        // ComponentActivity and Activity without reentering here.
        MauiStartupTrace.MarkRepeat("super.onCreate-direct");
        CallDeclaringSuperOnCreate();
        MauiStartupTrace.MarkRepeat("super.onCreate-direct-end");
        if (Window is not null)
            WindowCompat.SetDecorFitsSystemWindows(Window, false);

        var application = Microsoft.Maui.IPlatformApplication.Current?.Application;
        if (application is not null)
            this.CreatePlatformWindow(application, null);
        else
            MauiStartupTrace.MarkRepeat("platform-app-missing");
        MauiStartupTrace.MarkRepeat("profiling-onCreate-ready");
    }

    private void CallDeclaringSuperOnCreate()
    {
        var candidates = new[]
        {
            "androidx.appcompat.app.AppCompatActivity",
            "androidx.fragment.app.FragmentActivity",
            "androidx.activity.ComponentActivity",
            "android.app.Activity"
        };

        foreach (var name in candidates)
        {
            var klass = Java.Lang.Class.ForName(name);
            IntPtr methodId = IntPtr.Zero;
            var methods = klass.GetDeclaredMethods();
            if (methods is null)
                continue;

            var declared = false;
            foreach (var method in methods)
            {
                if (!string.Equals(method.Name, "onCreate", StringComparison.Ordinal))
                    continue;
                var parameters = method.GetParameterTypes();
                if (parameters is null || parameters.Length != 1)
                    continue;

                declared = true;
                GC.KeepAlive(method);
                break;
            }

            if (!declared)
                continue;

            try
            {
                methodId = JNIEnv.GetMethodID(klass.Handle, "onCreate", "(Landroid/os/Bundle;)V");
            }
            catch (Java.Lang.Throwable)
            {
                methodId = IntPtr.Zero;
            }

            if (methodId == IntPtr.Zero)
                continue;

            MauiStartupTrace.MarkRepeat("super.onCreate-" + name);
            JNIEnv.CallNonvirtualVoidMethod(Handle, klass.Handle, methodId, new JValue(IntPtr.Zero));
            GC.KeepAlive(klass);
            return;
        }

        MauiStartupTrace.MarkRepeat("super.onCreate-missing");
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        Microsoft.Maui.ApplicationModel.Platform.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        AndroidLocalNetworkPermission.Complete(requestCode, grantResults);
    }

    private async Task StartMediaLibraryAfterFirstPaintAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var failsafe = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            failsafe.CancelAfter(MediaLibraryStartFailsafe);
            try
            {
                await K7.Clients.Shared.Services.FirstPaintSignal.WaitAsync(failsafe.Token);
                await Task.Delay(MediaLibraryIdleDelayMs, failsafe.Token);
            }
            catch (System.OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // No first paint within the failsafe (hung WebView): start anyway so media
                // controls and Android Auto still get the session.
                MauiStartupTrace.Mark("MediaLibrary-start-failsafe");
            }

            if (cancellationToken.IsCancellationRequested)
                return;

            // Build the service's singleton graph on a worker thread so OnCreate (main thread)
            // only pays for the Media3 objects, which must be created on the main looper.
            await Task.Run(() => K7MediaLibraryService.WarmUpDependencies(), cancellationToken);

            if (cancellationToken.IsCancellationRequested)
                return;

            _mediaLibraryWarm = true;
            TryStartMediaLibrary();
        }
        catch (System.OperationCanceledException)
        {
            // Activity destroyed before the service start.
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("K7-Startup", "MediaLibrary deferred start failed: " + ex);
        }
    }

    /// <summary>
    /// Starts the media service, or restarts it when Android stopped it. A start from the
    /// background is refused (the app left the foreground during the deferred start): the
    /// flag stays clear so OnResume tries again, otherwise the music UI has no player.
    /// </summary>
    private void TryStartMediaLibrary()
    {
        if (!_mediaLibraryWarm || IsFinishing || IsDestroyed)
            return;
        if (_mediaLibraryStarted && K7MediaLibraryService.IsRunning)
            return;

        try
        {
            MauiStartupTrace.Mark("MediaLibrary-StartService");
            StartService(new Intent(this, typeof(K7MediaLibraryService)));
            _mediaLibraryStarted = true;
        }
        catch (Exception ex)
        {
            _mediaLibraryStarted = false;
            global::Android.Util.Log.Warn("K7-Startup", "MediaLibrary start refused: " + ex.Message);
        }
    }

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is { Action: KeyEventActions.Down })
        {
            switch (e.KeyCode)
            {
                case Keycode.Back:
                    var page = GetBlazorPage();
                    if (page is not null)
                    {
                        page.HandleBackButton();
                        return true;
                    }
                    break;
                case Keycode.MediaPlayPause or Keycode.MediaPlay or Keycode.MediaPause:
                    var playerPage = GetBlazorPage();
                    if (playerPage is not null)
                    {
                        playerPage.HandleMediaPlayPause();
                        return true;
                    }
                    break;
                case Keycode.MediaStop:
                    var stopPage = GetBlazorPage();
                    if (stopPage is not null)
                    {
                        stopPage.HandleMediaStop();
                        return true;
                    }
                    break;
            }
        }

        // Dedicated FF/RW (not D-pad). Must intercept here: native video chrome owns input
        // and these keycodes never reach Blazor or D-pad skip handling.
        if (e is not null && VideoRemoteTransportKeys.IsAndroidSkip((int)e.KeyCode))
        {
            var skipPage = GetBlazorPage();
            if (skipPage is not null
                && skipPage.TryHandleMediaSkip(
                    VideoRemoteTransportKeys.IsAndroidSkipForward((int)e.KeyCode),
                    isKeyUp: e.Action == KeyEventActions.Up,
                    isRepeat: e.Action == KeyEventActions.Down && e.RepeatCount > 0))
            {
                return true;
            }
        }

        // While video is up, deliver DPAD via EvaluateJavascript (not WebView key routing).
        // Native pass-through can go quiet after scrub/seek even when the WebView has focus.
        // After TV wake the same thing happens on select-profile: the page is painted,
        // Android focus is on another view, and the remote does nothing.
        if (e is not null && IsDpadNavigationKey(e.KeyCode))
        {
            var dpadPage = GetBlazorPage();
            if (dpadPage?.TryForwardTvVideoDpad(e) == true)
                return true;
            if (dpadPage?.TryForwardTvShellDpad(e) == true)
                return true;
        }

        if (e is not null && IsSelectKeyCode(e.KeyCode))
        {
            var selectPage = GetBlazorPage();
            if (selectPage is not null && TryHandleTvSelectKey(e, selectPage))
                return true;
        }

        return base.DispatchKeyEvent(e);
    }

    private static bool IsDpadNavigationKey(Keycode keyCode) =>
        keyCode is Keycode.DpadLeft or Keycode.DpadRight or Keycode.DpadUp or Keycode.DpadDown
            or Keycode.SystemNavigationLeft or Keycode.SystemNavigationRight
            or Keycode.SystemNavigationUp or Keycode.SystemNavigationDown;

    private bool TryHandleTvSelectKey(KeyEvent e, BlazorPage page)
    {
        switch (e.Action)
        {
            case KeyEventActions.Down:
                if (e.RepeatCount > 0)
                {
                    if (_selectLongPressFired)
                        return true;

                    var heldRepeat = e.EventTime - _selectDownTime;
                    if (heldRepeat < 600)
                        return false;

                    _selectLongPressFired = true;
                    page.NotifyTvRemoteSelect("long", (int)e.KeyCode, heldRepeat);
                    return true;
                }

                _selectDownTime = e.EventTime;
                _selectLongPressFired = false;
                page.NotifyTvRemoteSelect("down", (int)e.KeyCode, 0);
                return true;

            case KeyEventActions.Up:
                var heldMs = e.EventTime - _selectDownTime;
                // Unpaired up (process sleep / cold start) produced heldMs~4e8 and weird clicks.
                if (_selectDownTime <= 0 || heldMs < 0 || heldMs > 60_000)
                {
                    _selectDownTime = 0;
                    _selectLongPressFired = false;
                    return true;
                }

                var phase = _selectLongPressFired ? "long-up" : "up";
                page.NotifyTvRemoteSelect(phase, (int)e.KeyCode, heldMs);
                return true;

            default:
                return false;
        }
    }

    private static bool IsSelectKeyCode(Keycode keyCode) =>
        keyCode is Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter or Keycode.ButtonA;

    private BlazorPage? GetBlazorPage() => AndroidBlazorHost.PageFor(this);

    protected override void OnUserLeaveHint()
    {
        AndroidPictureInPicture.Current?.OnUserLeaveHint();
        base.OnUserLeaveHint();
    }

    public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, Configuration? newConfig)
    {
        base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);
        AndroidPictureInPicture.Current?.OnModeChanged(isInPictureInPictureMode);
    }

    private void RegisterPipReceiver()
    {
        _pipReceiver = new PipPlayPauseReceiver();
        var filter = new IntentFilter(AndroidPictureInPicture.PlayPauseAction);
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            RegisterReceiver(_pipReceiver, filter, ReceiverFlags.NotExported);
        else
            RegisterReceiver(_pipReceiver, filter);
    }

    protected override void OnPause()
    {
        _selectDownTime = 0;
        _selectLongPressFired = false;
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        TryStartMediaLibrary();
        AndroidBlazorHost.CloseStaleWindows(this);
        GetBlazorPage()?.RecoverAfterHostResume();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        // OnResume runs before the window can take focus, so RequestFocus there is a no-op
        // and the remote stays dead on the painted select-profile page.
        if (hasFocus)
            GetBlazorPage()?.RestoreInputAfterWindowFocus();
    }

    protected override void OnDestroy()
    {
        if (_pipReceiver is not null)
        {
            UnregisterReceiver(_pipReceiver);
            _pipReceiver = null;
        }

        _mediaLibraryStartCts?.Cancel();
        _mediaLibraryStartCts = null;
        AndroidStartupLottieOverlay.Dismiss();
        base.OnDestroy();
    }
}

internal sealed class PipPlayPauseReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action == AndroidPictureInPicture.PlayPauseAction)
            AndroidPictureInPicture.TogglePlayback();
    }
}
