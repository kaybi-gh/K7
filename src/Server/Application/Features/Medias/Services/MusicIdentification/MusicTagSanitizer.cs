using System.Text.RegularExpressions;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Drops placeholder tag values ("Unknown Album", "Track 01", a ripper URL) before they take
/// part in the folder consensus. A junk tag is worse than no tag: it wins over a good folder name.
/// </summary>
public static partial class MusicTagSanitizer
{
    public static string? CleanAlbum(string? value) => Clean(value, allowNumberedPlaceholder: false);

    public static string? CleanArtist(string? value) => Clean(value, allowNumberedPlaceholder: false);

    public static string? CleanTitle(string? value) => Clean(value, allowNumberedPlaceholder: false);

    public static bool IsJunk(string? value) => Clean(value, allowNumberedPlaceholder: false) is null;

    private static string? Clean(string? value, bool allowNumberedPlaceholder)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();

        if (PlaceholderRegex().IsMatch(trimmed))
            return null;

        if (!allowNumberedPlaceholder && NumberedPlaceholderRegex().IsMatch(trimmed))
            return null;

        if (UrlRegex().IsMatch(trimmed))
            return null;

        // Only punctuation or symbols ("???", "---").
        return trimmed.Any(char.IsLetterOrDigit) ? trimmed : null;
    }

    // "Unknown", "Unknown Album", "Artiste inconnu", "Untitled", "N/A", "No Title"
    [GeneratedRegex(
        @"^(?:(?:unknown|untitled|inconnue?|sans\s+titre|no\s+(?:title|name|artist|album)|none|null|n\s*/?\s*a|new\s+album|nouvel\s+album)(?:\s+(?:album|artist|artiste|title|titre|track|piste|disc|disque))?|(?:album|artist|artiste|titre|title)\s+(?:inconnue?|unknown))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    // "Track 01", "Piste 3", "Audio Track 12", "Titre 4", "Track01"
    [GeneratedRegex(
        @"^(?:audio\s*)?(?:track|piste|titre|title|pista)\s*\d{1,3}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedPlaceholderRegex();

    // "www.site.com", "http://...", "Ripped by site.net"
    [GeneratedRegex(
        @"(?:https?://|www\.)|\b[a-z0-9\-]+\.(?:com|net|org|info|biz|ru|cc|to|me)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlRegex();
}
