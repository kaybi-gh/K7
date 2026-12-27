namespace K7.Clients.Shared.UI.Helpers;

/// <summary>An SVG drawn in code, used as the CSS mask of an element (both spellings).</summary>
internal static class SvgMask
{
    public static string Style(string svg)
    {
        var encoded = Uri.EscapeDataString(svg);
        return $"-webkit-mask-image: url(\"data:image/svg+xml,{encoded}\"); mask-image: url(\"data:image/svg+xml,{encoded}\");";
    }
}
