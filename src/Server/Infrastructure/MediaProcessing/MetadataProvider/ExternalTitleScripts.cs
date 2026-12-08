namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Tells a title someone can read from one they cannot. A provider that has no title in the
/// language asked gives the original one: fine in Spanish or German, not in Japanese, Korean
/// or Russian for an account that reads French. The test is the writing, not the language:
/// a title with a letter outside the Latin alphabet is unreadable for a language written in it.
/// </summary>
internal static class ExternalTitleScripts
{
    // Languages written in another alphabet: their own titles are what their readers want,
    // and nothing says a title in a third writing is worse for them than the English one.
    private static readonly HashSet<string> _otherWritings = new(StringComparer.OrdinalIgnoreCase)
    {
        "ja", "zh", "ko", "ru", "uk", "be", "bg", "sr", "mk", "el", "he", "ar", "fa", "ur",
        "hi", "bn", "ta", "te", "ml", "kn", "mr", "gu", "pa", "th", "ka", "hy", "km", "lo", "my", "si", "am", "kk", "mn"
    };

    /// <summary>True when English titles stand in for the unreadable ones of this language.</summary>
    public static bool StandsInFor(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return false;

        var separator = language.IndexOfAny(['-', '_']);
        return !_otherWritings.Contains(separator < 0 ? language : language[..separator]);
    }

    /// <summary>True when the title holds a letter that is not of the Latin alphabet.</summary>
    public static bool IsUnreadable(string? title)
    {
        if (string.IsNullOrEmpty(title))
            return false;

        foreach (var c in title)
        {
            // Latin letters with their accents end at U+024F; U+1E00 to U+1EFF holds more of them.
            if (char.IsLetter(c) && c > '\u024F' && c is not (>= '\u1E00' and <= '\u1EFF'))
                return true;
        }

        return false;
    }
}
