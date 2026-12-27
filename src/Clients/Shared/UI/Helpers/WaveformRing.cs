using System.Globalization;
using System.Text;
using K7.Shared.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The waveform of a track drawn as a ring, for the "ring" skin of the full
/// screen music player. The ring is open at the top, where the times stand along its curve, and runs clockwise
/// from one end of the opening to the other.
/// </summary>
public static class WaveformRing
{
    public const int BarCount = 160;

    /// <summary>Opening of the ring at its top, for the times of a track under ten minutes.</summary>
    public const double GapDegrees = 30;

    // In a 200 x 200 box: bars start outside the cover and never leave the box.
    private const double Center = 100;
    private const double InnerRadius = 83;
    private const double MinLength = 2.5;
    private const double MaxLength = 15;
    private const double PlainRadius = 97.5;

    /// <summary>
    /// Opening of the ring for the times of a track: the ends of the ring stay close to the text,
    /// which has more digits on a long track. It depends on the duration alone, so it never moves
    /// while the track plays. The times of a waveform sit nearer to the center, where the same
    /// text covers a wider angle: its opening is wider, so both rings leave the same air.
    /// </summary>
    public static double OpeningFor(double durationSeconds, bool plain = true) => durationSeconds switch
    {
        >= 3600 => plain ? 38 : 46,
        >= 600 => plain ? 35 : 43,
        _ => plain ? GapDegrees : 37
    };

    /// <summary>
    /// CSS mask (both spellings) of the waveform in a style. Without peaks the level is the same
    /// all along, so the ring still works as a progress ring.
    /// </summary>
    public static string MaskStyle(
        IReadOnlyList<float>? peaks,
        AudioWaveformStyle style = AudioWaveformStyle.Lines,
        double opening = GapDegrees) =>
        SvgMask.Style(style is AudioWaveformStyle.Solid ? Solid(peaks, opening) : Lines(peaks, opening));

    // One shape: the levels along the outside, then back along the edge of the cover.
    private static string Solid(IReadOnlyList<float>? peaks, double opening)
    {
        var sb = new StringBuilder(BarCount * 20);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 200'><path fill='white' stroke='white' stroke-width='1' stroke-linejoin='round' d='M");
        AppendPoint(sb, 0, InnerRadius, opening);
        for (var i = 0; i <= BarCount; i++)
        {
            sb.Append(" L");
            AppendPoint(sb, (double)i / BarCount, InnerRadius + MinLength + BarLevel(peaks, Math.Min(i, BarCount - 1)) * (MaxLength - MinLength), opening);
        }

        sb.Append(" L");
        AppendPoint(sb, 1, InnerRadius, opening);
        sb.AppendFormat(CultureInfo.InvariantCulture, " A{0},{0} 0 1 0 ", InnerRadius);
        AppendPoint(sb, 0, InnerRadius, opening);
        return sb.Append(" Z'/></svg>").ToString();
    }

    private static void AppendPoint(StringBuilder sb, double fraction, double radius, double opening)
    {
        var angle = AngleAt(fraction, opening) * Math.PI / 180;
        sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F1},{1:F1}", Center + radius * Math.Sin(angle), Center - radius * Math.Cos(angle));
    }

    private static string Lines(IReadOnlyList<float>? peaks, double opening)
    {
        var sb = new StringBuilder(BarCount * 40);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 200'>");
        sb.Append("<path fill='none' stroke='white' stroke-width='1.6' stroke-linecap='round' d='");
        for (var i = 0; i < BarCount; i++)
        {
            // From one end to the other: the same air on both sides of the times.
            var angle = AngleAt((double)i / (BarCount - 1), opening) * Math.PI / 180;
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
        return sb.ToString();
    }

    /// <summary>
    /// The two arcs of the plain ring, as SVG paths: the played part and the rest. They touch each
    /// other, and open around the handle while the position is being changed. They are drawn, not
    /// masked: a mask made again at each move of the pointer blinks while the browser decodes it.
    /// </summary>
    public static (string Played, string Left) PlainArcs(double position, bool open, double opening = GapDegrees)
    {
        // Half of the handle, the air next to it and the round end of the arc.
        var cut = open ? 2.2 : 0;
        var angle = AngleAt(position, opening);
        return (Arc(opening / 2, angle - cut), Arc(angle + cut, 360 - opening / 2));
    }

    // Nothing when the cut reaches the end of the ring.
    private static string Arc(double from, double to)
    {
        if (to <= from)
            return string.Empty;

        var sb = new StringBuilder("M");
        AppendPolar(sb, from, PlainRadius);
        AppendArc(sb, to, PlainRadius, large: to - from > 180, clockwise: true);
        return sb.ToString();
    }

    /// <summary>
    /// Outline that follows the shape of the ring, from one end of the opening to the other, for
    /// the ring under the pointer or selected.
    /// </summary>
    public static string OutlinePath(bool plain, double opening = GapDegrees)
    {
        // Edges of the drawing, then the same air as the other outlines.
        const double air = 1.5;
        var inner = (plain ? PlainRadius - 1.3 : InnerRadius - 0.8) - air;
        var outer = (plain ? PlainRadius + 1.3 : InnerRadius + MaxLength + 0.8) + air;
        var corner = plain ? (outer - inner) / 2 : 3;
        var pad = (plain ? 1.3 : 0.8) + air;
        var start = opening / 2 - Degrees(pad, inner);
        var end = 360 - start;

        var sb = new StringBuilder("M");
        AppendPolar(sb, start + Degrees(corner, outer), outer);
        AppendArc(sb, end - Degrees(corner, outer), outer, large: true, clockwise: true);
        AppendArc(sb, end, outer - corner, corner);
        sb.Append(" L");
        AppendPolar(sb, end, inner + corner);
        AppendArc(sb, end - Degrees(corner, inner), inner, corner);
        AppendArc(sb, start + Degrees(corner, inner), inner, large: true, clockwise: false);
        AppendArc(sb, start, inner + corner, corner);
        sb.Append(" L");
        AppendPolar(sb, start, outer - corner);
        AppendArc(sb, start + Degrees(corner, outer), outer, corner);
        return sb.Append(" Z").ToString();
    }

    // Angle that a length covers along a circle.
    private static double Degrees(double length, double radius) => length / radius * 180 / Math.PI;

    private static void AppendPolar(StringBuilder sb, double degrees, double radius)
    {
        var angle = degrees * Math.PI / 180;
        sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", Center + radius * Math.Sin(angle), Center - radius * Math.Cos(angle));
    }

    // Along the ring, to an angle.
    private static void AppendArc(StringBuilder sb, double degrees, double radius, bool large, bool clockwise)
    {
        sb.AppendFormat(CultureInfo.InvariantCulture, " A{0:0.##},{0:0.##} 0 {1} {2} ", radius, large ? 1 : 0, clockwise ? 1 : 0);
        AppendPolar(sb, degrees, radius);
    }

    // A rounded corner of the outline.
    private static void AppendArc(StringBuilder sb, double degrees, double radius, double corner)
    {
        sb.AppendFormat(CultureInfo.InvariantCulture, " A{0:0.##},{0:0.##} 0 0 1 ", corner);
        AppendPolar(sb, degrees, radius);
    }

    /// <summary>
    /// Baseline of the times in the opening, so that they carry on the ring: they stand on the same
    /// line as the waveform, and the plain line runs through the middle of their digits.
    /// </summary>
    public static double TimesRadius(bool plain, double fontSize)
    {
        // Digits of Manrope, against the size of the font.
        const double digitHeight = 0.72;
        return plain ? PlainRadius - fontSize * digitHeight / 2 : InnerRadius - 0.8;
    }

    /// <summary>Path, in the box of the ring, of a text that follows the curve in the opening.</summary>
    public static string OpeningPath(double radius, double opening = GapDegrees)
    {
        var half = opening / 2 * Math.PI / 180;
        var dx = radius * Math.Sin(half);
        var y = Center - radius * Math.Cos(half);
        return string.Format(CultureInfo.InvariantCulture, "M{0:F2},{2:F2} A{3},{3} 0 0 1 {1:F2},{2:F2}", Center - dx, Center + dx, y, radius);
    }

    /// <summary>Angle in degrees, clockwise from the top, of a position in the track (0 to 1).</summary>
    public static double AngleAt(double fraction, double opening = GapDegrees) =>
        opening / 2 + Math.Clamp(fraction, 0, 1) * (360 - opening);

    /// <summary>Level (0 to 1) of one bar: the loudest peak of the slice of the track it stands for.</summary>
    public static double BarLevel(IReadOnlyList<float>? peaks, int bar, int count = BarCount)
    {
        if (peaks is not { Count: > 0 })
            return 0;

        var from = (int)((long)bar * peaks.Count / count);
        var to = Math.Max(from + 1, (int)((long)(bar + 1) * peaks.Count / count));
        var level = 0f;
        for (var i = from; i < to && i < peaks.Count; i++)
            level = Math.Max(level, peaks[i]);

        return Math.Clamp(level, 0, 1);
    }

    /// <summary>
    /// Position in the track (0 to 1) for a pointer at (x, y) over a ring whose box is given:
    /// the angle from the top, clockwise. In the opening of the ring, the nearest end counts.
    /// </summary>
    public static double FractionAt(double x, double y, double left, double top, double width, double height, double opening = GapDegrees)
    {
        var dx = x - (left + width / 2);
        var dy = (top + height / 2) - y;
        var angle = Math.Atan2(dx, dy);
        if (angle < 0)
            angle += 2 * Math.PI;

        var degrees = angle * 180 / Math.PI;
        return Math.Clamp((degrees - opening / 2) / (360 - opening), 0, 1);
    }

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
}
