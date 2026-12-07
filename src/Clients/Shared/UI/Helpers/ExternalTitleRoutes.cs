using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Addresses of titles the server may not have.</summary>
public static class ExternalTitleRoutes
{
    public const string MovieKind = "movies";
    public const string SerieKind = "series";
    public const string ArtistKind = "artists";
    public const string AlbumKind = "albums";

    /// <summary>Not a kind of title: the segment of the page of a person.</summary>
    public const string PersonKind = "persons";

    /// <summary>The page of the title in the catalog when the account can open it, its page outside the catalog otherwise.</summary>
    public static string Href(MediaType mediaType, string externalId, Guid? catalogMediaId = null)
    {
        // The server rarely has everything an artist released: its card keeps leading to the
        // page that lists it all, which links to the artist in the catalog.
        if (catalogMediaId is { } mediaId && mediaType != MediaType.MusicArtist)
            return CatalogHref(mediaType, mediaId);

        return $"/discover/{ToKind(mediaType)}/{Uri.EscapeDataString(externalId)}";
    }

    /// <summary>The page of a media of the catalog.</summary>
    public static string CatalogHref(MediaType mediaType, Guid mediaId) => mediaType switch
    {
        MediaType.Serie => $"/series/{mediaId}",
        MediaType.MusicAlbum => $"/music/albums/{mediaId}",
        MediaType.MusicArtist => $"/music/artists/{mediaId}",
        _ => $"/movies/{mediaId}"
    };

    /// <summary>The page of a person in the catalog when the server has them, their page outside the catalog otherwise.</summary>
    public static string PersonHref(string personExternalId, Guid? catalogPersonId = null) =>
        catalogPersonId is { } personId
            ? $"/persons/{personId}"
            : $"/discover/{PersonKind}/{Uri.EscapeDataString(personExternalId)}";

    public static bool IsMusic(MediaType mediaType) => mediaType is MediaType.MusicAlbum or MediaType.MusicArtist;

    public static string ToKind(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => SerieKind,
        MediaType.MusicArtist => ArtistKind,
        MediaType.MusicAlbum => AlbumKind,
        _ => MovieKind
    };

    /// <summary>Null when the address names something else than a movie, a series, an artist or an album.</summary>
    public static MediaType? ParseKind(string? kind) => kind?.ToLowerInvariant() switch
    {
        MovieKind => MediaType.Movie,
        SerieKind => MediaType.Serie,
        ArtistKind => MediaType.MusicArtist,
        AlbumKind => MediaType.MusicAlbum,
        _ => null
    };
}
