using System.Globalization;
using System.Text;

namespace K7.Shared.Diagnostics;

/// <summary>
/// Keeps Serilog lines whose timestamp falls in a window ending at <paramref name="until"/>.
/// Lines without a timestamp stay with the entry they follow.
/// </summary>
public static class DiagnosticLogWindow
{
    public static string Extract(string? text, DateTimeOffset until, TimeSpan window, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0)
            return "";

        var from = until - window;
        var untilLimit = until.AddMinutes(1);
        var kept = new List<string>();
        var keep = false;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (TryParseTimestamp(line, out var timestamp))
                keep = timestamp >= from && timestamp <= untilLimit;

            if (keep)
                kept.Add(line);
        }

        if (kept.Count == 0)
            return "";

        var result = string.Join('\n', kept);
        if (Encoding.UTF8.GetByteCount(result) <= maxBytes)
            return result;

        var utf8 = Encoding.UTF8.GetBytes(result);
        var start = Math.Max(0, utf8.Length - maxBytes);
        while (start < utf8.Length && (utf8[start] & 0xC0) == 0x80)
            start++;

        var tail = Encoding.UTF8.GetString(utf8, start, utf8.Length - start);
        var newline = tail.IndexOf('\n');
        if (newline >= 0 && newline < tail.Length - 1)
            tail = tail[(newline + 1)..];

        return tail;
    }

    public static bool TryParseTimestamp(string line, out DateTimeOffset timestamp)
    {
        timestamp = default;
        if (line.Length < 19 || !char.IsDigit(line[0]))
            return false;

        var end = line.IndexOf(" [", StringComparison.Ordinal);
        var head = end > 19 ? line[..end] : line[..Math.Min(line.Length, 33)];
        return DateTimeOffset.TryParse(
            head,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out timestamp);
    }
}
