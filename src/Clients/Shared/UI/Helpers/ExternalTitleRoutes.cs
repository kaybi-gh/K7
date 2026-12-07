using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Addresses of titles the server may not have.</summary>
public static class ExternalTitleRoutes
{
    public const string MovieKind = "movies";
    public const string SerieKind = "series";

    /// <summary>The page of the title in the catalog when the account can open it, its page outside the catalog otherwise.</summary>
    public static string Href(MediaType mediaType, string externalId, Guid? catalogMediaId = null)
    {
        if (catalogMediaId is { } mediaId)
            return mediaType == MediaType.Serie ? $"/series/{mediaId}" : $"/movies/{mediaId}";

        return $"/discover/{ToKind(mediaType)}/{Uri.EscapeDataString(externalId)}";
    }

    public static string ToKind(MediaType mediaType) => mediaType == MediaType.Serie ? SerieKind : MovieKind;

    /// <summary>Null when the address names something else than a movie or a series.</summary>
    public static MediaType? ParseKind(string? kind) => kind?.ToLowerInvariant() switch
    {
        MovieKind => MediaType.Movie,
        SerieKind => MediaType.Serie,
        _ => null
    };
}
