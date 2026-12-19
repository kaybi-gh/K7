using K7.Clients.MAUI.Playback;

namespace K7.Clients.MAUI.Platforms.Linux;

/// <summary>
/// Hides the mouse cursor over the window while the player controls are hidden. GTK uses the
/// cursor of the nearest ancestor that sets one, so the window covers the whole overlay.
/// </summary>
internal static class LinuxIdleCursor
{
    private static Gtk.Window? _hiddenWindow;

    public static void Hide()
    {
        if (_hiddenWindow is not null)
            return;

        if (Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is not Gtk.Window window)
            return;

        try
        {
            window.SetCursor(Gdk.Cursor.NewFromName("none", null));
            _hiddenWindow = window;
        }
        catch (Exception ex)
        {
            VlcPlayerLog.Warn("gtk cursor hide " + ex.GetType().Name + " " + ex.Message);
        }
    }

    public static void Show()
    {
        if (_hiddenWindow is not { } window)
            return;

        _hiddenWindow = null;
        try
        {
            window.SetCursor(null);
        }
        catch (Exception ex)
        {
            VlcPlayerLog.Warn("gtk cursor show " + ex.GetType().Name + " " + ex.Message);
        }
    }
}
