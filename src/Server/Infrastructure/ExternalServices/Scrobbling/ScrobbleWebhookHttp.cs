using System.Net;
using System.Net.Sockets;
using K7.Server.Application.Common.Security;

namespace K7.Server.Infrastructure.ExternalServices.Scrobbling;

/// <summary>Thrown at connection time when every address of the host is out of bounds.</summary>
public sealed class OutboundAddressRefusedException(bool isLocal)
    : Exception(isLocal
        ? "The address is on the local network of the server."
        : "The address is not allowed.")
{
    public bool IsLocal { get; } = isLocal;

    public static OutboundAddressRefusedException? Find(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OutboundAddressRefusedException refused)
                return refused;
        }

        return null;
    }
}

/// <summary>
/// HTTP clients of the scrobble webhooks, whose address is typed by a user. The two clients
/// have their own connections, so one opened for an administrator never serves another account.
/// </summary>
public static class ScrobbleWebhookHttp
{
    public const string PublicClient = "ScrobbleWebhookPublic";
    public const string LocalClient = "ScrobbleWebhookLocal";

    public static SocketsHttpHandler CreateHandler(bool allowLocalNetwork) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,

        // Behind a proxy, only the address of the proxy could be checked.
        UseProxy = false,
        ConnectCallback = (context, cancellationToken) =>
            ConnectAsync(context.DnsEndPoint, allowLocalNetwork, cancellationToken)
    };

    private static async ValueTask<Stream> ConnectAsync(
        DnsEndPoint endPoint,
        bool allowLocalNetwork,
        CancellationToken cancellationToken)
    {
        var resolved = await Dns.GetHostAddressesAsync(endPoint.Host, cancellationToken);
        var allowed = resolved.Where(a => OutboundAddress.IsAllowed(a, allowLocalNetwork)).ToArray();
        if (allowed.Length == 0 && resolved.Length > 0)
        {
            throw new OutboundAddressRefusedException(
                resolved.Any(a => OutboundAddress.Classify(a) == OutboundAddressClass.Local));
        }

        SocketException? lastError = null;
        foreach (var address in allowed)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, endPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                lastError = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw lastError ?? new SocketException((int)SocketError.HostNotFound);
    }
}
