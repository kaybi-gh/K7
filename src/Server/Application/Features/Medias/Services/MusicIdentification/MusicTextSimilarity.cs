using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Text normalization and similarity for album, artist and track names.
/// Tolerates case, accents, punctuation, edition suffixes and featured artists.
/// </summary>
public static partial class MusicTextSimilarity
{
    /// <summary>
    /// Lowercase, accents removed, punctuation turned into spaces, leading "the" dropped.
    /// Returns an empty string for null or blank input.
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            if (c == '&')
            {
                builder.Append(" and ");
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        var collapsed = WhitespaceRegex().Replace(builder.ToString(), " ").Trim();
        return collapsed.StartsWith("the ", StringComparison.Ordinal) && collapsed.Length > 4
            ? collapsed[4..]
            : collapsed;
    }

    /// <summary>
    /// <see cref="Normalize"/> after removing bracketed parts, featured artists, disc markers and
    /// edition suffixes ("Album (Deluxe Edition) [2011 Remaster] CD2" becomes "album").
    /// Falls back to the plain normalized value when stripping leaves nothing.
    /// </summary>
    public static string NormalizeStripped(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var stripped = StripDecorations(value);
        var normalized = Normalize(stripped);
        return normalized.Length > 0 ? normalized : Normalize(value);
    }

    /// <summary>
    /// Removes bracketed parts, featured artists, disc markers and edition suffixes, keeping the
    /// original casing. Returns the trimmed input when stripping would leave nothing.
    /// </summary>
    public static string StripDecorations(string value)
    {
        var result = BracketedRegex().Replace(value, " ");
        result = FeaturingRegex().Replace(result, " ");
        result = DiscMarkerRegex().Replace(result, " ");
        result = EditionSuffixRegex().Replace(result, " ");
        result = WhitespaceRegex().Replace(result, " ").Trim(' ', '-', '_', ',', ':');
        return result.Length > 0 ? result : value.Trim();
    }

    /// <summary>
    /// Similarity in [0, 1]. 1 for an exact normalized match, 0.95 when only decorations differ,
    /// otherwise the best of an edit-distance ratio and a token overlap.
    /// </summary>
    public static double Similarity(string? left, string? right)
    {
        var a = Normalize(left);
        var b = Normalize(right);
        if (a.Length == 0 || b.Length == 0)
            return 0;

        if (a == b)
            return 1;

        var strippedA = NormalizeStripped(left);
        var strippedB = NormalizeStripped(right);
        if (strippedA == strippedB)
            return 0.95;

        var plain = EditRatio(a, b);
        var stripped = EditRatio(strippedA, strippedB) * 0.95;
        var tokens = TokenOverlap(strippedA, strippedB) * 0.9;
        return Math.Max(plain, Math.Max(stripped, tokens));
    }

    private static double EditRatio(string a, string b)
    {
        var longest = Math.Max(a.Length, b.Length);
        return longest == 0 ? 0 : 1d - (double)EditDistance(a, b) / longest;
    }

    private static double TokenOverlap(string a, string b)
    {
        var tokensA = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var tokensB = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (tokensA.Count == 0 || tokensB.Count == 0)
            return 0;

        var shared = tokensA.Count(tokensB.Contains);
        return (double)shared / Math.Max(tokensA.Count, tokensB.Count);
    }

    private static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex BracketedRegex();

    [GeneratedRegex(@"\s+(?:feat\.?|ft\.?|featuring)\s+.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FeaturingRegex();

    [GeneratedRegex(@"\b(?:disc|disk|cd|dvd)\s*\d{1,2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscMarkerRegex();

    // " - Deluxe Edition", " - Remastered 2011", ": Expanded Edition"
    [GeneratedRegex(
        @"\s*[\-:]\s*(?:(?:\d{4}\s+)?(?:deluxe|remaster(?:ed)?|expanded|special|limited|anniversary|collector'?s?|bonus|super\s+deluxe)\b.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EditionSuffixRegex();
}
