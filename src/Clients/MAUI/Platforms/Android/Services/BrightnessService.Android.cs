using Android.Provider;
using Android.Views;

namespace K7.Clients.MAUI.Services;

public partial class BrightnessService
{
    // 0 is BRIGHTNESS_OVERRIDE_OFF and can blank the display on some devices, so stay above it.
    // Since Android 12 brightness is a float that the system raises to the panel minimum.
    // Older versions use 1-255 steps. 1/255 is too bright as a floor on recent panels:
    // the scale is linear, so it sits near 11% of the system slider.
    private static readonly float _minWindowBrightness = OperatingSystem.IsAndroidVersionAtLeast(31)
        ? 0.0001f
        : 1f / 255f;

    public partial void SetBrightness(double brightness)
    {
        _brightness = Math.Clamp(brightness, 0, 1);

        var activity = Platform.CurrentActivity;
        if (activity?.Window?.Attributes is null) return;

        if (!_overridden)
        {
            _originalBrightness = activity.Window.Attributes.ScreenBrightness;
            _overridden = true;
        }

        var lp = activity.Window.Attributes;
        lp.ScreenBrightness = Math.Max((float)_brightness, _minWindowBrightness);
        activity.Window.Attributes = lp;
    }

    public partial void ResetBrightness()
    {
        var activity = Platform.CurrentActivity;
        if (activity?.Window?.Attributes is not null && _overridden)
        {
            var lp = activity.Window.Attributes;
            lp.ScreenBrightness = _originalBrightness >= 0
                ? _originalBrightness
                : WindowManagerLayoutParams.BrightnessOverrideNone;
            activity.Window.Attributes = lp;
        }

        _overridden = false;
        _originalBrightness = -1f;
    }

    private partial double ReadCurrentBrightness()
    {
        var activity = Platform.CurrentActivity;
        if (activity?.Window?.Attributes is not null)
        {
            var windowBrightness = activity.Window.Attributes.ScreenBrightness;
            if (windowBrightness >= 0)
                return windowBrightness;
        }

        var resolver = activity?.ContentResolver;
        if (resolver is null)
            return _brightness;

        var raw = Settings.System.GetInt(resolver, Settings.System.ScreenBrightness, 128);
        return Math.Clamp(raw / 255.0, 0, 1);
    }
}
