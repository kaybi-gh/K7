using Android.Content.PM;

namespace K7.Clients.MAUI.Platforms.Android;

/// <summary>
/// Android 17 (API 37) runtime permission for LAN access. Asked once per process.
/// A denial is remembered so setup and Cast do not open the dialog again.
/// </summary>
internal static class AndroidLocalNetworkPermission
{
    private const int RequestCode = 37;
    private static readonly object Gate = new();
    private static TaskCompletionSource<bool>? _pending;
    private static bool _asked;

    public static bool IsRequired => OperatingSystem.IsAndroidVersionAtLeast(37);

    public static bool IsGranted
    {
        get
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(37))
                return true;

            var activity = Platform.CurrentActivity;
            if (activity is null)
                return false;

            return activity.CheckSelfPermission(global::Android.Manifest.Permission.AccessLocalNetwork) == Permission.Granted;
        }
    }

    public static Task<bool> EnsureAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(37) || IsGranted)
            return Task.FromResult(true);

        lock (Gate)
        {
            if (_pending is not null)
                return _pending.Task;

            if (_asked)
                return Task.FromResult(false);

            var activity = Platform.CurrentActivity;
            if (activity is null)
                return Task.FromResult(false);

            _asked = true;
            _pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                activity.RequestPermissions([global::Android.Manifest.Permission.AccessLocalNetwork], RequestCode);
            }
            catch (Exception)
            {
                _pending.TrySetResult(false);
            }

            return _pending.Task;
        }
    }

    public static void Complete(int requestCode, Permission[] grantResults)
    {
        if (requestCode != RequestCode)
            return;

        var granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
        _pending?.TrySetResult(granted);
    }
}
