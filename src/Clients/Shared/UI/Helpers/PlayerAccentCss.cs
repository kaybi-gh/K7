using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Colors of the controls of the players. A player is dark whatever the theme, and a dark cover gave a dark button with a dark icon: both colors are kept readable here.
/// </summary>
public static class PlayerAccentCss
{
    /// <summary>Contrast of the color of a cover with its icon, and so with the dark player too.</summary>
    public const double CoverContrast = 6;

    /// <summary>Contrast of the accent of the theme with the dark player.</summary>
    public const double ThemeContrast = 3;

    /// <summary>Progress of a video while the color of the media is being read.</summary>
    public const string NeutralProgress = "#ffffff";

    /// <summary>Icons alone on the player when the picked color is too dark for them.</summary>
    public const string LightIcon = "#cfcfcf";

    private const string PlayerBackground = "#0a0a0a";

    /// <summary>Progress and volume of the video player, web and native (#rrggbb).</summary>
    /// <param name="mediaColor">Color of the media (<see cref="MediaColor"/>), null when it has none.</param>
    /// <param name="themeAccent">Accent of the theme (#rrggbb), used without a media color or when the user prefers it.</param>
    /// <param name="accent">What gives its color to the progress.</param>
    /// <param name="custom">The color of <see cref="PlayerAccent.Custom"/>.</param>
    public static string VideoProgress(string? mediaColor, string themeAccent, PlayerAccent accent, string? custom = null) =>
        Resolve(mediaColor, themeAccent, accent, custom).Color;

    /// <summary>The color the page of the media has: the one of its backdrop, or else of its poster.</summary>
    public static string? MediaColor(MediaDto? media) =>
        ColorOf(media, MetadataPictureType.Backdrop) ?? ColorOf(media, MetadataPictureType.Poster);

    private static string? ColorOf(MediaDto? media, MetadataPictureType type) =>
        media?.Pictures?.FirstOrDefault(p => p.Type == type && !string.IsNullOrWhiteSpace(p.DominantColor))?.DominantColor;

    /// <summary>Inline variables of the music player.</summary>
    /// <param name="coverColor">Dominant color of the cover, null when unknown.</param>
    /// <param name="themeAccent">Accent of the theme (#rrggbb), used without a cover color or when the user prefers it.</param>
    /// <param name="accent">What gives their color to the controls.</param>
    /// <param name="custom">The color of <see cref="PlayerAccent.Custom"/>.</param>
    public static string Style(string? coverColor, string themeAccent, PlayerAccent accent, string? custom = null)
    {
        var dominant = DominantColorCss.TryParseRgbComponents(coverColor, out var r, out var g, out var b)
            ? $"--dominant-color: {r},{g},{b}; "
            : "";
        var (color, ink) = Resolve(coverColor, themeAccent, accent, custom);
        return $"{dominant}--player-accent: {color}; --player-on-accent: {ink}; --player-icon: {IconColor(color)};";
    }

    /// <summary>The color of the controls for an icon alone on the player: a black picked by the user suits a button with its icon, not an icon on a dark background, which turns light grey. Barely lighter than the color, it would vanish once dimmed (shuffle and repeat when off).</summary>
    public static string IconColor(string color) =>
        ThemeColorMath.ContrastRatio(color, PlayerBackground) >= ThemeContrast ? color : LightIcon;

    private static (string Color, string Ink) Resolve(string? picture, string themeAccent, PlayerAccent accent, string? custom)
    {
        // As picked, black included: whoever wants it dark gets it dark.
        if (accent is PlayerAccent.Custom && ThemeColorMath.IsHex(custom))
            return (ThemeColorMath.Normalize(custom!), ThemeColorMath.ReadableInkOn(custom!));

        var color = DominantColorCss.ToHexColor(picture);
        if (accent is PlayerAccent.Auto && ThemeColorMath.IsHex(color))
            return (ThemeColorMath.Tint(color!, ThemeColorMath.DarkInk, CoverContrast), ThemeColorMath.DarkInk);

        var theme = ThemeColorMath.EnsureContrast(themeAccent, PlayerBackground, ThemeContrast);
        return (theme, theme == ThemeColorMath.Normalize(themeAccent) ? "var(--color-text-on-accent)" : ThemeColorMath.ReadableInkOn(theme));
    }
}
