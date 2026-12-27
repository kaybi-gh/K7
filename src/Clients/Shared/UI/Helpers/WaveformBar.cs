using System.Globalization;
using System.Text;
using K7.Shared.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The waveform of a track drawn along the seek bar of the full screen music player, as a CSS
/// mask stretched to the box of the bar.
/// </summary>
public static class WaveformBar
{
    /// <summary>Lines of the "lines" style: far enough from each other on the narrowest phone.</summary>
    public const int LineCount = 96;

    // Shortest line or thinnest shape, so a silence still shows the bar.
    private const float MinLevel = 0.005f;

    /// <summary>CSS mask (both spellings) of the waveform in a style.</summary>
    public static string MaskStyle(IReadOnlyList<float> peaks, AudioWaveformStyle style) =>
        SvgMask.Style(style is AudioWaveformStyle.Solid ? Solid(peaks) : Lines(peaks));

    // The lines keep their width in pixels whatever the width of the bar. Their round ends need
    // room in the box: a line never takes its whole height.
    private static string Lines(IReadOnlyList<float> peaks)
    {
        const double step = 1000d / LineCount;
        var sb = new StringBuilder(LineCount * 32);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1000 100' preserveAspectRatio='none'>");
        sb.Append("<path fill='none' stroke='white' stroke-width='2' stroke-linecap='round' vector-effect='non-scaling-stroke' d='");
        for (var i = 0; i < LineCount; i++)
        {
            var half = Math.Max(WaveformRing.BarLevel(peaks, i, LineCount), MinLevel) * 46;
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "M{0:F1},{1:F1} V{2:F1} ",
                (i + 0.5) * step,
                50 - half,
                50 + half);
        }

        sb.Append("'/></svg>");
        return sb.ToString();
    }

    private static string Solid(IReadOnlyList<float> peaks)
    {
        var count = peaks.Count;
        const float w = 1000f;
        const float h = 100f;
        const float mid = h / 2;
        var step = w / Math.Max(count - 1, 1);

        var sb = new StringBuilder(count * 80);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1000 100' preserveAspectRatio='none'>");
        sb.Append("<path d='");

        // Top half: left to right with smooth cubic Béziers
        for (var i = 0; i < count; i++)
        {
            var x = i * step;
            var amplitude = Math.Max(peaks[i], MinLevel) * mid;
            var y = mid - amplitude;

            if (i == 0)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "M{0:F1},{1:F1}", x, y);
            }
            else
            {
                var prevX = (i - 1) * step;
                var cpX = (prevX + x) / 2;
                var prevY = mid - Math.Max(peaks[i - 1], MinLevel) * mid;
                sb.AppendFormat(CultureInfo.InvariantCulture, " C{0:F1},{1:F1} {2:F1},{3:F1} {4:F1},{5:F1}",
                    cpX, prevY, cpX, y, x, y);
            }
        }

        // Bottom half: right to left (mirror) with smooth cubic Béziers
        for (var i = count - 1; i >= 0; i--)
        {
            var x = i * step;
            var amplitude = Math.Max(peaks[i], MinLevel) * mid;
            var y = mid + amplitude;

            if (i == count - 1)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " L{0:F1},{1:F1}", x, y);
            }
            else
            {
                var nextX = (i + 1) * step;
                var cpX = (nextX + x) / 2;
                var nextY = mid + Math.Max(peaks[i + 1], MinLevel) * mid;
                sb.AppendFormat(CultureInfo.InvariantCulture, " C{0:F1},{1:F1} {2:F1},{3:F1} {4:F1},{5:F1}",
                    cpX, nextY, cpX, y, x, y);
            }
        }

        sb.Append(" Z' fill='white'/>");
        sb.Append("</svg>");
        return sb.ToString();
    }
}
