namespace K7.Clients.MAUI.Services;

/// <summary>
/// Windows compact overlay only shrinks the whole app window, and Linux GTK4 cannot
/// pin a window above others. The button stays hidden on those hosts.
/// </summary>
internal sealed class UnsupportedPictureInPictureService : IPictureInPictureService
{
    public event Action<bool>? IsActiveChanged
    {
        add { }
        remove { }
    }

    public bool IsSupported => false;

    public bool IsActive => false;

    public bool TryEnter() => false;

    public bool TryExit() => false;
}
