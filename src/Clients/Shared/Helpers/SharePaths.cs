namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Routes of the public share pages. The link token always sits in the URL fragment, which
/// browsers never send to the server. Pages inside a share keep it there: the address stays a
/// working link when it is copied, opened in another browser or reloaded after the visitor
/// session ended.
/// </summary>
public static class SharePaths
{
    public const string Landing = "/" + ShareLinkBuilder.PagePath;

    /// <summary>The link of a share: its id in the path (link previews), its token in the fragment.</summary>
    public static string Link(Guid shareId, string token) =>
        WithToken($"{Landing}/{shareId}", token);

    public static string Media(Guid shareId, Guid mediaId, string? token = null) =>
        WithToken($"{Landing}/{shareId}/m/{mediaId}", token);

    private static string WithToken(string path, string? token) =>
        string.IsNullOrEmpty(token) ? path : $"{path}#{token}";
}
