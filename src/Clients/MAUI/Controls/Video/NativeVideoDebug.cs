namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Native-video diagnostics. <see cref="Log"/> goes to adb logcat and to <see cref="Sink"/>,
/// which the host points at the client diagnostic log so the lines land in the diagnostic
/// report. <see cref="Trace"/> is logcat only, for periodic lines that would flood the report.
/// Release strips Info/Warn, so these always use Error. Filter with:
/// adb logcat -s K7NativeVideo:E *:S
/// </summary>
internal static class NativeVideoDebug
{
    public const string Tag = "K7NativeVideo";

    /// <summary>Flip to false to silence without removing call sites.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>Receives every <see cref="Log"/> line. Must not throw into the player.</summary>
    public static Action<string>? Sink { get; set; }

    public static void Log(string message)
    {
        if (!Enabled)
            return;

        Trace(message);
        try
        {
            Sink?.Invoke(message);
        }
        catch
        {
        }
    }

    public static void Trace(string message)
    {
        if (!Enabled)
            return;

#if ANDROID
        global::Android.Util.Log.Error(Tag, message);
#else
        System.Diagnostics.Debug.WriteLine("[" + Tag + "] " + message);
#endif
    }

    public static void Warn(string message) => Log(message);
}
