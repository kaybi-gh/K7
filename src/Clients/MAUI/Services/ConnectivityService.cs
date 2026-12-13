using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;

namespace K7.Clients.MAUI.Services;

public class ConnectivityService : IConnectivityService
{
    public bool IsOnline => IsOnlineAccess(Connectivity.Current.NetworkAccess);

    public bool IsWifi => Connectivity.Current.ConnectionProfiles.Contains(ConnectionProfile.WiFi);

    public bool IsCellular
    {
        get
        {
            var profiles = Connectivity.Current.ConnectionProfiles.ToArray();
            return PlaybackQualitySelector.UsesCellularQuality(
                profiles.Contains(ConnectionProfile.Cellular),
                profiles.Contains(ConnectionProfile.WiFi),
                profiles.Contains(ConnectionProfile.Ethernet));
        }
    }

    public event Action<bool>? ConnectivityChanged;

    public ConnectivityService()
    {
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
    }

    /// <summary>
    /// Whether the server may be reachable. Only <see cref="NetworkAccess.None"/> is offline:
    /// a self-hosted server is often on a LAN with no upstream Internet, which the system reports
    /// as <see cref="NetworkAccess.Local"/> or <see cref="NetworkAccess.ConstrainedInternet"/>.
    /// A call that still fails falls back to the offline journal.
    /// </summary>
    public static bool IsOnlineAccess(NetworkAccess access) => access != NetworkAccess.None;

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        ConnectivityChanged?.Invoke(IsOnlineAccess(e.NetworkAccess));
    }
}
