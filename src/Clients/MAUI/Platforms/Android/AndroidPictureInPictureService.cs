using Android.App;
using Android.Content;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Util;
using K7.Clients.MAUI.Controls.Video;
using K7.Clients.MAUI.Services;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using Debug = System.Diagnostics.Debug;
using Rect = Android.Graphics.Rect;

namespace K7.Clients.MAUI.Platforms.Android;

internal static class AndroidPictureInPicture
{
    public const string PlayPauseAction = "com.k7.maui.action.PIP_PLAY_PAUSE";

    public static AndroidPictureInPictureService? Current { get; set; }

    public static void TogglePlayback() => Current?.TogglePlayback();
}

internal sealed class AndroidPictureInPictureService : IPictureInPictureService
{
    private readonly IPlayerService _player;
    private bool _active;

    public AndroidPictureInPictureService(IPlayerService player)
    {
        _player = player;
        AndroidPictureInPicture.Current = this;
        _player.IsVisibleChanged += OnPlayerSignal;
        _player.PlaybackStateChanged += OnPlaybackSignal;
        _player.SourceChanged += OnSourceSignal;
    }

    public event Action<bool>? IsActiveChanged;

    public bool IsSupported => !AndroidTelevision.IsDeviceTelevision();

    public bool IsActive => _active;

    public bool TryEnter()
    {
        if (!IsSupported || !_player.IsVisible)
            return false;

        var activity = CurrentActivity();
        if (activity is null || activity.IsFinishing)
            return false;

        if (activity.IsInPictureInPictureMode)
            return true;

        try
        {
            ApplyParams(activity);
            return activity.EnterPictureInPictureMode(BuildParams(activity));
        }
        catch (Exception ex)
        {
            Debug.WriteLine("K7 MAUI - picture in picture enter failed: " + ex.Message);
            return false;
        }
    }

    public bool TryExit()
    {
        var activity = CurrentActivity();
        if (activity is null || !activity.IsInPictureInPictureMode)
        {
            SetActive(false);
            return activity is not null;
        }

        try
        {
            var intent = new Intent(activity, typeof(MainActivity));
            intent.AddFlags(ActivityFlags.ReorderToFront | ActivityFlags.SingleTop);
            activity.StartActivity(intent);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("K7 MAUI - picture in picture exit failed: " + ex.Message);
            return false;
        }
    }

    internal void OnUserLeaveHint()
    {
        // Android 12+ enters from SetAutoEnterEnabled. Older releases need the hint.
        if (System.OperatingSystem.IsAndroidVersionAtLeast(31))
            return;

        if (ShouldAutoEnter())
            TryEnter();
    }

    internal void OnModeChanged(bool active) => SetActive(active);

    internal void TogglePlayback()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_player.PlaybackState is PlaybackState.Playing or PlaybackState.Buffering)
                _player.Pause();
            else
                _player.Play();
        });
    }

    private void OnPlayerSignal() => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnPlaybackSignal(PlaybackState _) => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnSourceSignal(K7.Clients.Shared.Models.PlayerSource _) =>
        MainThread.BeginInvokeOnMainThread(Refresh);

    private void Refresh()
    {
        if (!_player.IsVisible && _active)
            TryExit();

        var activity = CurrentActivity();
        if (activity is null || !IsSupported || activity.IsFinishing)
            return;

        try
        {
            ApplyParams(activity);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("K7 MAUI - picture in picture params failed: " + ex.Message);
        }
    }

    private void ApplyParams(MainActivity activity) =>
        activity.SetPictureInPictureParams(BuildParams(activity));

    private PictureInPictureParams BuildParams(MainActivity activity)
    {
        PictureInPictureAspect.GetRatio(
            _player.Source?.SourceVideoWidth ?? 0,
            _player.Source?.SourceVideoHeight ?? 0,
            out var ratioWidth,
            out var ratioHeight);

        var builder = new PictureInPictureParams.Builder()
            .SetAspectRatio(new Rational(ratioWidth, ratioHeight))!;

        var decor = activity.Window?.DecorView;
        if (decor is { Width: > 0, Height: > 0 })
            builder.SetSourceRectHint(new Rect(0, 0, decor.Width, decor.Height));

        var playing = _player.PlaybackState is PlaybackState.Playing or PlaybackState.Buffering;
        var iconId = playing
            ? global::Android.Resource.Drawable.IcMediaPause
            : global::Android.Resource.Drawable.IcMediaPlay;
        var title = playing ? NativeStrings.Pause : NativeStrings.Play;
        var icon = Icon.CreateWithResource(activity, iconId);
        var pending = PendingPlayPause(activity);
        if (icon is not null && pending is not null)
            builder.SetActions([new RemoteAction(icon, title, title, pending)]);

        if (System.OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            builder.SetAutoEnterEnabled(ShouldAutoEnter());
            builder.SetSeamlessResizeEnabled(true);
        }

        return builder.Build()!;
    }

    private bool ShouldAutoEnter() =>
        IsSupported
        && _player.IsVisible
        && _player.PlaybackState is PlaybackState.Playing or PlaybackState.Buffering;

    private static PendingIntent? PendingPlayPause(MainActivity activity)
    {
        var intent = new Intent(AndroidPictureInPicture.PlayPauseAction).SetPackage(activity.PackageName);
        var flags = PendingIntentFlags.UpdateCurrent;
        if (System.OperatingSystem.IsAndroidVersionAtLeast(23))
            flags |= PendingIntentFlags.Immutable;

        return PendingIntent.GetBroadcast(activity, requestCode: 0x4b37, intent, flags);
    }

    private static MainActivity? CurrentActivity() =>
        Microsoft.Maui.ApplicationModel.Platform.CurrentActivity as MainActivity;

    private void SetActive(bool active)
    {
        if (_active == active)
            return;

        _active = active;
        IsActiveChanged?.Invoke(active);
    }
}
