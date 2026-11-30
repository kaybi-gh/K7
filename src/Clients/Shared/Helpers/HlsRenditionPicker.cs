using K7.Clients.Shared.Models;

namespace K7.Clients.Shared.Helpers;

public readonly record struct HlsVideoTrackChoice(int Height, int Bitrate);

/// <summary>
/// Picks a video track inside an already-loaded multi-rendition master.
/// Returns -1 when Auto should leave the choice to the player.
/// Same height: original is the higher bitrate, an encode rung is the lower one.
/// </summary>
public static class HlsRenditionPicker
{
    public static int PickIndex(IReadOnlyList<HlsVideoTrackChoice> tracks, VideoQualityOption? quality)
    {
        if (quality is null || quality.IsAuto || tracks.Count == 0)
            return -1;

        var atHeight = new List<(HlsVideoTrackChoice Track, int Index)>();
        for (var i = 0; i < tracks.Count; i++)
        {
            if (tracks[i].Height == quality.Height)
                atHeight.Add((tracks[i], i));
        }

        if (atHeight.Count == 0)
        {
            var best = 0;
            var bestScore = int.MaxValue;
            var bestBitrate = -1;
            for (var i = 0; i < tracks.Count; i++)
            {
                var score = Math.Abs(tracks[i].Height - quality.Height);
                if (score < bestScore || (score == bestScore && tracks[i].Bitrate > bestBitrate))
                {
                    best = i;
                    bestScore = score;
                    bestBitrate = tracks[i].Bitrate;
                }
            }

            return best;
        }

        var picked = atHeight[0];
        foreach (var candidate in atHeight)
        {
            var better = quality.IsOriginal
                ? candidate.Track.Bitrate > picked.Track.Bitrate
                : candidate.Track.Bitrate < picked.Track.Bitrate;
            if (better)
                picked = candidate;
        }

        return picked.Index;
    }
}
