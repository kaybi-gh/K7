using System.Globalization;
using K7.Clients.Shared.Interfaces;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The subtitle appearance of the video player settings, as a Cast receiver draws it.
/// The receiver only has generic fonts, so K7's own fonts fall back to sans-serif.
/// </summary>
public static class CastTextStyleMapping
{
    public static CastTextStyle FromSettings(VideoPlayerSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var font = settings.SubtitleFontFamily switch
        {
            SubtitleFontFamily.Serif => CastTextFont.Serif,
            SubtitleFontFamily.Monospace => CastTextFont.Monospace,
            _ => CastTextFont.SansSerif
        };
        var fontScale = settings.SubtitleFontSize switch
        {
            SubtitleFontSize.Small => 0.8,
            SubtitleFontSize.Large => 1.3,
            _ => 1.0
        };
        var backgroundAlpha = (byte)Math.Round(Math.Clamp(settings.SubtitleBackgroundOpacity, 0, 1) * 255);

        return new CastTextStyle(
            ToCastColor(settings.SubtitleFontColor, alpha: null),
            ToCastColor("#000000", backgroundAlpha),
            settings.SubtitleShadowEnabled ? CastTextEdge.DropShadow : CastTextEdge.None,
            ToCastColor(settings.SubtitleShadowColor, alpha: null),
            fontScale,
            font);
    }

    /// <summary>Cast colors are #RRGGBBAA, where K7 settings hold #RGB, #RRGGBB or #AARRGGBB.</summary>
    public static string ToCastColor(string? color, byte? alpha)
    {
        SubtitleStyleHelper.TryParseHexColor(color, out var a, out var r, out var g, out var b);
        var finalAlpha = alpha ?? a;
        return string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}{finalAlpha:X2}");
    }
}
