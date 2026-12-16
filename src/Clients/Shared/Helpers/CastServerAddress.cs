using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// A Cast receiver fetches the stream itself, so it needs a server address it can reach on its
/// own. A loopback address (localhost, 127.0.0.1, ::1, *.localhost) points at the receiver, not
/// at the server: Cast is hidden then.
/// </summary>
public static class CastServerAddress
{
    public static bool IsReachableByReceiver(IK7ServerService? server) =>
        IsReachableByReceiver(server?.GetAbsoluteUri("/"));

    public static bool IsReachableByReceiver(Uri? serverUri)
    {
        if (serverUri is null || !serverUri.IsAbsoluteUri)
            return false;

        if (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps)
            return false;

        if (serverUri.IsLoopback)
            return false;

        var host = serverUri.IdnHost.TrimEnd('.');
        return !host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }
}
