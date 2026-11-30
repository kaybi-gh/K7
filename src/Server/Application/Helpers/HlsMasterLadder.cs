using K7.Server.Domain.Constants;

namespace K7.Server.Application.Helpers;

/// <summary>
/// One video rung of a multi-rendition HLS master. Remux uses the quality name
/// "original". Encode rungs use the ladder name (720p, 1080p, ...).
/// </summary>
public sealed record HlsLadderRung(
    string QualityName,
    int Width,
    int Height,
    int Bandwidth,
    int AverageBandwidth,
    bool IsRemux);

/// <summary>
/// Builds the video ladder for a master that lists every playable rung.
/// Callers that omit <see cref="QueryParameter"/> keep a single variant.
/// </summary>
public static class HlsMasterLadder
{
    public const string QueryParameter = "Ladder";

    public const string AllValue = "all";

    public const string RemuxQueryParameter = "Remux";

    public static bool IsAll(string? value) =>
        string.Equals(value, AllValue, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<HlsLadderRung> Build(
        VideoResolution source,
        long? sourceBitrate,
        bool allowRemux,
        int? maxEncodeHeight)
    {
        var encodes = Constants.VideoQualities.Values
            .Where(quality => quality.Height <= source.Height)
            .Where(quality => maxEncodeHeight is not int cap || quality.Height <= cap)
            .OrderByDescending(quality => quality.Height)
            .Select(quality => new HlsLadderRung(
                quality.Name,
                quality.Width,
                quality.Height,
                quality.MaxBitrate,
                quality.AverageBitrate,
                IsRemux: false))
            .ToList();

        if (encodes.Count == 0)
        {
            var lowest = Constants.VideoQualities.Values.OrderBy(quality => quality.Height).First();
            encodes.Add(new HlsLadderRung(
                lowest.Name,
                lowest.Width,
                lowest.Height,
                lowest.MaxBitrate,
                lowest.AverageBitrate,
                IsRemux: false));
        }

        if (!allowRemux)
            return encodes;

        // hls.js orders same-height rungs by AVERAGE-BANDWIDTH and tries the last
        // one first. A tie keeps playlist order, so the encode sits above the remux
        // and auto stays on the transcode. Keep both figures strictly above that encode.
        var sameHeight = encodes.FirstOrDefault(rung => rung.Height == source.Height);
        var floor = (long)source.MaxBitrate + 1;
        var averageFloor = sameHeight is not null
            ? (long)sameHeight.AverageBandwidth + 1
            : source.AverageBitrate;
        var bandwidth = ClampBandwidth(sourceBitrate is > 0
            ? Math.Max(sourceBitrate.Value, floor)
            : floor);
        var average = ClampBandwidth(sourceBitrate is > 0
            ? Math.Max((long)(sourceBitrate.Value * 0.8), averageFloor)
            : averageFloor);

        var remux = new HlsLadderRung(
            "original",
            source.Width,
            source.Height,
            bandwidth,
            average,
            IsRemux: true);

        var ladder = new List<HlsLadderRung> { remux };
        ladder.AddRange(encodes);
        return ladder;
    }

    /// <summary>
    /// Players that only open the first variant stay on the requested rung.
    /// Auto and original keep the default order (remux, then encodes high to low).
    /// </summary>
    public static IReadOnlyList<HlsLadderRung> WithPreferredFirst(
        IReadOnlyList<HlsLadderRung> rungs,
        string? preferredQuality)
    {
        if (rungs.Count <= 1
            || string.IsNullOrEmpty(preferredQuality)
            || preferredQuality.Equals("original", StringComparison.OrdinalIgnoreCase)
            || preferredQuality.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return rungs;
        }

        var preferredIndex = -1;
        for (var i = 0; i < rungs.Count; i++)
        {
            if (rungs[i].QualityName.Equals(preferredQuality, StringComparison.OrdinalIgnoreCase))
            {
                preferredIndex = i;
                break;
            }
        }

        if (preferredIndex <= 0)
            return rungs;

        var ordered = new List<HlsLadderRung>(rungs.Count) { rungs[preferredIndex] };
        for (var i = 0; i < rungs.Count; i++)
        {
            if (i != preferredIndex)
                ordered.Add(rungs[i]);
        }

        return ordered;
    }

    private static int ClampBandwidth(long bits)
    {
        if (bits <= 0)
            return 1;

        if (bits > int.MaxValue)
            return int.MaxValue;

        return (int)bits;
    }
}
