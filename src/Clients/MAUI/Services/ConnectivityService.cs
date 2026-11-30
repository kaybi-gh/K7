using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;

namespace K7.Clients.MAUI.Services;

public class ConnectivityService : IConnectivityService
{
    public bool IsOnline => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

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

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        var isOnline = e.NetworkAccess == NetworkAccess.Internet;
        ConnectivityChanged?.Invoke(isOnline);
    }
}
