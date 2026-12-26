using K7.Clients.Shared.Helpers;
using K7.Shared.Theming;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Colors of the controls of the full screen music player. The player is dark whatever the
/// theme, and a dark cover gave a dark button with a dark icon: both colors are kept readable here.
/// </summary>
public static class PlayerAccentCss
{
    /// <summary>Contrast of the color of a cover with its icon, and so with the dark player too.</summary>
    public const double CoverContrast = 6;

    /// <summary>Contrast of the accent of the theme with the dark player.</summary>
    public const double ThemeContrast = 3;

    private const string PlayerBackground = "#0a0a0a";

    /// <summary>
    /// Inline variables of the player. <c>--player-accent-source</c> is the color before any
    /// correction, for the layouts that lighten it in their own way.
    /// </summary>
    /// <param name="coverColor">Dominant color of the cover, null when unknown.</param>
    /// <param name="themeAccent">Accent of the theme (#rrggbb), used without a cover color or when the user prefers it.</param>
    /// <param name="useTheme">The controls take the accent of the theme.</param>
    public static string Style(string? coverColor, string themeAccent, bool useTheme)
    {
        var cover = DominantColorCss.ToHexColor(coverColor);
        if (!ThemeColorMath.IsHex(cover))
            cover = null;

        var dominant = DominantColorCss.TryParseRgbComponents(coverColor, out var r, out var g, out var b)
            ? $"--dominant-color: {r},{g},{b}; "
            : "";

        if (cover is null || useTheme)
        {
            var accent = ThemeColorMath.EnsureContrast(themeAccent, PlayerBackground, ThemeContrast);
            var ink = accent == ThemeColorMath.Normalize(themeAccent)
                ? "var(--color-text-on-accent)"
                : ThemeColorMath.ReadableInkOn(accent);
            return $"{dominant}--player-accent-source: {accent}; --player-accent: {accent}; --player-on-accent: {ink};";
        }

        var readable = ThemeColorMath.EnsureContrast(cover, ThemeColorMath.DarkInk, CoverContrast);
        return $"{dominant}--player-accent-source: {ThemeColorMath.Normalize(cover)}; --player-accent: {readable}; --player-on-accent: {ThemeColorMath.DarkInk};";
    }
}
