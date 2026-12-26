using System.Globalization;
using System.Text;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The waveform of a track drawn as a ring of radial bars, for the "ring" skin of the full
/// screen music player. The ring is open at the top, where the times stand, and runs clockwise
/// from one end of the opening to the other.
/// </summary>
public static class WaveformRing
{
    public const int BarCount = 160;

    /// <summary>Opening of the ring at its top. The styles start their gradient at half of it.</summary>
    public const double GapDegrees = 56;

    // In a 200 x 200 box: bars start outside the cover and never leave the box.
    private const double Center = 100;
    private const double InnerRadius = 83;
    private const double MinLength = 2.5;
    private const double MaxLength = 15;

    /// <summary>
    /// CSS mask (both spellings) showing the bars. Without peaks every bar has the same short
    /// length, so the ring still works as a progress ring.
    /// </summary>
    public static string MaskStyle(IReadOnlyList<float>? peaks)
    {
        var sb = new StringBuilder(BarCount * 40);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 200'>");
        sb.Append("<path fill='none' stroke='white' stroke-width='1.6' stroke-linecap='round' d='");
        for (var i = 0; i < BarCount; i++)
        {
            var angle = AngleAt((double)i / BarCount) * Math.PI / 180;
            var sin = Math.Sin(angle);
            var cos = Math.Cos(angle);
            var outer = InnerRadius + MinLength + BarLevel(peaks, i) * (MaxLength - MinLength);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "M{0:F1},{1:F1} L{2:F1},{3:F1} ",
                Center + InnerRadius * sin,
                Center - InnerRadius * cos,
                Center + outer * sin,
                Center - outer * cos);
        }

        sb.Append("'/></svg>");
        var encoded = Uri.EscapeDataString(sb.ToString());
        return $"-webkit-mask-image: url(\"data:image/svg+xml,{encoded}\"); mask-image: url(\"data:image/svg+xml,{encoded}\");";
    }

    /// <summary>CSS mask (both spellings) of the plain ring: one thin arc, no waveform.</summary>
    public static string PlainMaskStyle()
    {
        const double radius = 97.5;
        var half = GapDegrees / 2 * Math.PI / 180;
        var dx = radius * Math.Sin(half);
        var y = Center - radius * Math.Cos(half);
        var svg = string.Format(
            CultureInfo.InvariantCulture,
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 200'>"
            + "<path d='M{0:F2},{2:F2} A{3},{3} 0 1 1 {1:F2},{2:F2}' fill='none' stroke='white' stroke-width='2.6' stroke-linecap='round'/></svg>",
            Center + dx,
            Center - dx,
            y,
            radius);
        var encoded = Uri.EscapeDataString(svg);
        return $"-webkit-mask-image: url(\"data:image/svg+xml,{encoded}\"); mask-image: url(\"data:image/svg+xml,{encoded}\");";
    }

    /// <summary>Angle in degrees, clockwise from the top, of a position in the track (0 to 1).</summary>
    public static double AngleAt(double fraction) =>
        GapDegrees / 2 + Math.Clamp(fraction, 0, 1) * (360 - GapDegrees);

    /// <summary>Level (0 to 1) of one bar: the loudest peak of the slice of the track it stands for.</summary>
    public static double BarLevel(IReadOnlyList<float>? peaks, int bar)
    {
        if (peaks is not { Count: > 0 })
            return 0;

        var from = (int)((long)bar * peaks.Count / BarCount);
        var to = Math.Max(from + 1, (int)((long)(bar + 1) * peaks.Count / BarCount));
        var level = 0f;
        for (var i = from; i < to && i < peaks.Count; i++)
            level = Math.Max(level, peaks[i]);

        return Math.Clamp(level, 0, 1);
    }

    /// <summary>
    /// Position in the track (0 to 1) for a pointer at (x, y) over a ring whose box is given:
    /// the angle from the top, clockwise. In the opening of the ring, the nearest end counts.
    /// </summary>
    public static double FractionAt(double x, double y, double left, double top, double width, double height)
    {
        var dx = x - (left + width / 2);
        var dy = (top + height / 2) - y;
        var angle = Math.Atan2(dx, dy);
        if (angle < 0)
            angle += 2 * Math.PI;

        var degrees = angle * 180 / Math.PI;
        return Math.Clamp((degrees - GapDegrees / 2) / (360 - GapDegrees), 0, 1);
    }
}
