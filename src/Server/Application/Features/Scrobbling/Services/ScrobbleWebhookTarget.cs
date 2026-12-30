namespace K7.Server.Application.Features.Scrobbling.Services;

/// <summary>What a scrobble webhook may ask for: an HTTP or HTTPS address, by POST or PUT.</summary>
public static class ScrobbleWebhookTarget
{
    public const string InvalidUrlMessage = "Webhook URL must be an absolute HTTP or HTTPS URL.";
    public const string InvalidMethodMessage = "Webhook method must be POST or PUT.";

    public static Uri? ParseUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : null;

    /// <summary>POST when none is given, null when the method is not allowed.</summary>
    public static HttpMethod? ParseMethod(string? method) => method?.Trim().ToUpperInvariant() switch
    {
        null or "" or "POST" => HttpMethod.Post,
        "PUT" => HttpMethod.Put,
        _ => null
    };
}
