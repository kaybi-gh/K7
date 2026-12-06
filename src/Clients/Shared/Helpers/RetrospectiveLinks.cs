using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Helpers;

public static class RetrospectiveLinks
{
    public const string PagePath = "retrospective";

    /// <summary>
    /// Public link of a retrospective. The token sits in the URL fragment: browsers never
    /// send a fragment to the server, so it stays out of request logs and proxies. The link
    /// points at the server, not at the app shell (a native client has no public URL).
    /// The id in the path opens nothing by itself: it lets the server title the preview
    /// of the link when it is pasted in a chat.
    /// </summary>
    public static string Build(IK7ServerService serverService, Guid linkId, string token)
    {
        var link = $"/{PagePath}/{linkId}#{token}";
        return serverService.GetAbsoluteUri(link.TrimStart('/'))?.AbsoluteUri ?? link;
    }

    /// <summary>The IANA id of the time zone of this device, when the platform knows one.</summary>
    public static string GetLocalTimeZoneId()
    {
        var id = TimeZoneInfo.Local.Id;
        return TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana) ? iana : id;
    }
}
