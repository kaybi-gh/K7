using System.Globalization;
using System.Text.RegularExpressions;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>Who gives the identifier typed in a search.</summary>
public enum ExternalIdentifierSource
{
    Tmdb,
    Imdb,
    Tvdb,
    MusicBrainz
}

/// <summary>
/// A title named by its identifier in a search: with the prefix of its provider
/// ("tmdb:603", "imdb:tt0133093", "tvdb:81189", "mbid:..."), or by the address of its page there.
/// </summary>
/// <param name="MediaTypes">The kinds it can be: an address often names the kind, a prefix never does.</param>
public sealed partial record ExternalIdentifierReference(
    ExternalIdentifierSource Source, string Id, IReadOnlyList<MediaType> MediaTypes)
{
    private static readonly MediaType[] _videos = [MediaType.Movie, MediaType.Serie];
    private static readonly MediaType[] _music = [MediaType.MusicArtist, MediaType.MusicAlbum];

    public bool IsMusic => Source == ExternalIdentifierSource.MusicBrainz;

    /// <summary>
    /// False for anything else, which is then searched by name: an identifier without a prefix
    /// (several providers number their titles, and "1917" is a movie), or a prefix in front of
    /// something that is not an identifier.
    /// </summary>
    public static bool TryParse(string? query, out ExternalIdentifierReference reference)
    {
        var text = query?.Trim() ?? string.Empty;
        var parsed = FromAddress(text) ?? FromPrefix(text);
        reference = parsed!;
        return parsed is not null;
    }

    private static ExternalIdentifierReference? FromPrefix(string text)
    {
        var separator = text.IndexOf(':');
        if (separator <= 0)
            return null;

        var id = text[(separator + 1)..].Trim();
        return text[..separator].TrimEnd().ToLowerInvariant() switch
        {
            "tmdb" => Create(ExternalIdentifierSource.Tmdb, id, _videos),
            "imdb" => Create(ExternalIdentifierSource.Imdb, id, _videos),
            "tvdb" => Create(ExternalIdentifierSource.Tvdb, id, [MediaType.Serie]),
            "mbid" or "musicbrainz" or "lidarr" => Create(ExternalIdentifierSource.MusicBrainz, id, _music),
            _ => null
        };
    }

    private static ExternalIdentifierReference? FromAddress(string text)
    {
        // An address is often copied without its scheme.
        var address = text.Contains("://", StringComparison.Ordinal) ? text : $"https://{text}";
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return null;

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (IsHost(uri, "themoviedb.org") && segments.Length >= 2)
        {
            // "/movie/603-the-matrix": the name after the number is decoration.
            var id = segments[1].Split('-')[0];
            return segments[0].ToLowerInvariant() switch
            {
                "movie" => Create(ExternalIdentifierSource.Tmdb, id, [MediaType.Movie]),
                "tv" => Create(ExternalIdentifierSource.Tmdb, id, [MediaType.Serie]),
                _ => null
            };
        }

        if (IsHost(uri, "imdb.com"))
        {
            // "/title/tt0133093/", or "/fr/title/tt0133093/" in another language.
            var title = Array.FindIndex(segments, s => s.Equals("title", StringComparison.OrdinalIgnoreCase));
            return title >= 0 && title + 1 < segments.Length
                ? Create(ExternalIdentifierSource.Imdb, segments[title + 1], _videos)
                : null;
        }

        if (IsHost(uri, "musicbrainz.org") && segments.Length >= 2)
        {
            return segments[0].ToLowerInvariant() switch
            {
                "artist" => Create(ExternalIdentifierSource.MusicBrainz, segments[1], [MediaType.MusicArtist]),
                "release-group" => Create(ExternalIdentifierSource.MusicBrainz, segments[1], [MediaType.MusicAlbum]),
                _ => null
            };
        }

        return null;
    }

    private static bool IsHost(Uri uri, string host) =>
        uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
        || uri.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase);

    private static ExternalIdentifierReference? Create(
        ExternalIdentifierSource source, string id, IReadOnlyList<MediaType> mediaTypes)
    {
        var normalized = source switch
        {
            ExternalIdentifierSource.MusicBrainz => Guid.TryParseExact(id, "D", out var mbid) ? mbid.ToString("D") : null,
            ExternalIdentifierSource.Imdb => ImdbId().IsMatch(id) ? id.ToLowerInvariant() : null,
            _ => int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
                ? number.ToString(CultureInfo.InvariantCulture)
                : null
        };

        return normalized is null ? null : new ExternalIdentifierReference(source, normalized, mediaTypes);
    }

    [GeneratedRegex(@"^tt[0-9]{5,12}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImdbId();
}
