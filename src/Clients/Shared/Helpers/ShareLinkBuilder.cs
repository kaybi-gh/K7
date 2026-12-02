using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Helpers;

public static class ShareLinkBuilder
{
    public const string PagePath = "share";

    /// <summary>
    /// Public link of a share. The token sits in the URL fragment: browsers never send a
    /// fragment to the server, so the token stays out of request logs and proxies. The share
    /// id is in the path, which is all the server sees: enough to describe the shared media
    /// to the apps that show a preview of a link, not enough to open the share.
    /// The link points at the server, not at the app shell (a native client has no public URL).
    /// </summary>
    public static string Build(IK7ServerService serverService, Guid shareId, string token)
    {
        var link = SharePaths.Link(shareId, token);
        return serverService.GetAbsoluteUri(link.TrimStart('/'))?.AbsoluteUri ?? link;
    }
}
