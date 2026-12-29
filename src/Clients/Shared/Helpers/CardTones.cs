using System.Globalization;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Colors of a card made from the one that was chosen for it. Only its hue is free: a light or a
/// vivid color still leaves its text readable, and the cards of a page read as one set.
/// </summary>
public static class CardTones
{
    private const double MaxCoverLightness = 0.34;
    private const double MaxCoverChroma = 0.075;
    private const double MinCoverTileLightness = 0.46;
    private const double MaxCoverTileLightness = 0.55;
    private const double MaxCoverTileChroma = 0.14;
    private const double TileLightness = 0.33;
    private const double MaxTileChroma = 0.055;
    private const double IconLightness = 0.83;
    private const double MaxIconChroma = 0.105;

    /// <summary>Behind the light text of a large card.</summary>
    public static string Cover(string color) =>
        Adjust(color, (l, c) => (Math.Min(l, MaxCoverLightness), Math.Min(c, MaxCoverChroma)));

    /// <summary>The square behind the light icon of a large card: the color as it was chosen, or close to it.</summary>
    public static string CoverTile(string color) =>
        Adjust(color, (l, c) => (Math.Clamp(l, MinCoverTileLightness, MaxCoverTileLightness), Math.Min(c, MaxCoverTileChroma)));

    /// <summary>The square behind the icon of a line.</summary>
    public static string Tile(string color) =>
        Adjust(color, (_, c) => (TileLightness, Math.Min(c, MaxTileChroma)));

    /// <summary>The icon on <see cref="Tile"/>. A gray stays gray.</summary>
    public static string Icon(string color) =>
        Adjust(color, (_, c) => (IconLightness, Math.Min(c * 2, MaxIconChroma)));

    // OKLCH: equal lightness looks equal whatever the hue. Anything but #RRGGBB is returned as it is.
    private static string Adjust(string color, Func<double, double, (double Lightness, double Chroma)> adjust)
    {
        var hex = color.Trim();
        if (hex.Length < 7 || hex[0] != '#'
            || !int.TryParse(hex.AsSpan(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return color;

        var (red, green, blue) = (ToLinear(rgb >> 16), ToLinear((rgb >> 8) & 0xFF), ToLinear(rgb & 0xFF));
        var l = Math.Cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue);
        var m = Math.Cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue);
        var s = Math.Cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue);
        var a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
        var b = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
        var hue = Math.Atan2(b, a);

        var (lightness, chroma) = adjust(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, Math.Sqrt(a * a + b * b));
        (a, b) = (chroma * Math.Cos(hue), chroma * Math.Sin(hue));
        l = Math.Pow(lightness + 0.3963377774 * a + 0.2158037573 * b, 3);
        m = Math.Pow(lightness - 0.1055613458 * a - 0.0638541728 * b, 3);
        s = Math.Pow(lightness - 0.0894841775 * a - 1.2914855480 * b, 3);
        return $"#{ToByte(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s):X2}"
            + $"{ToByte(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s):X2}"
            + $"{ToByte(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s):X2}";
    }

    private static double ToLinear(int channel)
    {
        var value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static int ToByte(double value)
    {
        var encoded = value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return (int)Math.Round(Math.Clamp(encoded, 0, 1) * 255);
    }
}
