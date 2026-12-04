using K7.Server.Application.Helpers;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Score of one provider candidate against a local album, each part in [0, 1].
/// </summary>
/// <param name="Total">
/// Weighted total. Names and counts that cannot be measured are left out of the weighting.
/// The tracks part is never left out: an unchecked tracklist counts as zero, so a candidate
/// known by its names only cannot outrank one whose tracks were compared.
/// </param>
/// <param name="AlbumTitle">Album name similarity, null when the local album name is unknown.</param>
/// <param name="Artist">Artist similarity, null when the local artist is unknown.</param>
/// <param name="Tracks">Track title and duration agreement, null until the tracklist is fetched.</param>
/// <param name="TrackCount">Track count agreement, null when the candidate count is unknown.</param>
public sealed record MusicAlbumCandidateScore(
    double Total,
    double? AlbumTitle,
    double? Artist,
    double? Tracks,
    double? TrackCount);

/// <summary>
/// Scores provider candidates on content (names, track titles, durations, track count)
/// instead of trusting the provider search rank, then maps the score to a confidence zone.
/// </summary>
public static class MusicAlbumCandidateScorer
{
    public const double HighThreshold = 0.80;
    public const double MediumThreshold = 0.60;

    /// <summary>A candidate whose tracks do not look like the local ones is never "high".</summary>
    public const double HighMinimumTracks = 0.60;

    /// <summary>Below this track agreement the album names matching is a coincidence.</summary>
    public const double MediumMinimumTracks = 0.35;

    private const double AlbumTitleWeight = 0.25;
    private const double ArtistWeight = 0.20;
    private const double TracksWeight = 0.45;
    private const double TrackCountWeight = 0.10;

    public static MusicAlbumCandidateScore Score(MusicAlbumLocalEvidence local, MusicAlbumCandidate candidate)
    {
        var albumTitle = ScoreAlbumTitle(local, candidate);
        var artist = ScoreArtist(local, candidate);
        var tracks = candidate.Tracks is { Count: > 0 } && local.Tracks.Count > 0
            ? ScoreTracks(local.Tracks, candidate.Tracks)
            : (double?)null;
        var trackCount = ScoreTrackCount(local.Tracks.Count, candidate.TrackCount ?? candidate.Tracks?.Count);

        var weighted = 0d;
        var weights = 0d;
        Accumulate(albumTitle, AlbumTitleWeight, ref weighted, ref weights);
        Accumulate(artist, ArtistWeight, ref weighted, ref weights);
        Accumulate(tracks ?? 0, TracksWeight, ref weighted, ref weights);
        Accumulate(trackCount, TrackCountWeight, ref weighted, ref weights);

        var total = weights > 0 ? weighted / weights : 0;
        return new MusicAlbumCandidateScore(total, albumTitle, artist, tracks, trackCount);
    }

    /// <summary>
    /// Confidence zone of a score. Without a fetched tracklist a candidate is low:
    /// names alone never validate an album ("Greatest Hits" by the right artist is not enough).
    /// </summary>
    public static MusicIdentificationConfidence Classify(MusicAlbumCandidateScore score)
    {
        if (score.Tracks is not double tracks)
            return MusicIdentificationConfidence.Low;

        if (score.Total >= HighThreshold && tracks >= HighMinimumTracks)
            return MusicIdentificationConfidence.High;

        if (score.Total >= MediumThreshold && tracks >= MediumMinimumTracks)
            return MusicIdentificationConfidence.Medium;

        return MusicIdentificationConfidence.Low;
    }

    private static double? ScoreAlbumTitle(MusicAlbumLocalEvidence local, MusicAlbumCandidate candidate)
    {
        var names = new[] { local.AlbumName, local.TagAlbum, local.FolderAlbum }
            .Where(static n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        if (names.Count == 0)
            return null;

        return names.Max(n => MusicTextSimilarity.Similarity(n, candidate.Title));
    }

    private static double? ScoreArtist(MusicAlbumLocalEvidence local, MusicAlbumCandidate candidate)
    {
        if (!string.IsNullOrWhiteSpace(local.MusicBrainzAlbumArtistId)
            && string.Equals(local.MusicBrainzAlbumArtistId, candidate.ArtistExternalId, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        var names = new[] { local.AlbumArtist, local.TagAlbumArtist, local.FolderArtist }
            .Where(static n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        if (names.Count == 0)
            return null;

        return names.Max(n => Math.Max(
            MusicTextSimilarity.Similarity(n, candidate.ArtistName),
            MusicTextSimilarity.Similarity(MusicArtistNameNormalizer.PrimaryArtist(n), candidate.ArtistName)));
    }

    /// <summary>
    /// Track count agreement. Not symmetric: fewer local files than the release is an ordinary
    /// incomplete copy (half penalty), more local files than the release has tracks cannot be
    /// that release (double penalty).
    /// </summary>
    private static double? ScoreTrackCount(int localCount, int? candidateCount)
    {
        if (localCount <= 0 || candidateCount is not > 0)
            return null;

        var candidate = candidateCount.Value;
        if (localCount <= candidate)
            return 1d - 0.5 * (candidate - localCount) / candidate;

        return Math.Max(0d, 1d - 2d * (localCount - candidate) / localCount);
    }

    /// <summary>
    /// Average, over the local tracks, of how well each one is found in the candidate.
    /// The same disc+track slot is tried first, then any track of the candidate by title
    /// (slightly discounted: a local numbering mistake should not sink a right album).
    /// </summary>
    private static double ScoreTracks(
        IReadOnlyList<MusicLocalTrack> localTracks,
        IReadOnlyList<MusicAlbumCandidateTrack> candidateTracks)
    {
        var total = 0d;
        foreach (var local in localTracks)
        {
            var slot = local.TrackNumber is int number
                ? candidateTracks.FirstOrDefault(c =>
                    c.TrackNumber == number
                    && MusicAlbumTrackMatchHelper.NormalizeDisc(c.DiscNumber)
                    == MusicAlbumTrackMatchHelper.NormalizeDisc(local.DiscNumber))
                : null;

            var best = slot is null ? 0 : ScoreTrack(local, slot);
            if (best < 0.95 && local.Title is not null)
            {
                var anywhere = candidateTracks.Max(c => ScoreTrack(local, c)) * 0.9;
                best = Math.Max(best, anywhere);
            }

            total += best;
        }

        return total / localTracks.Count;
    }

    private static double ScoreTrack(MusicLocalTrack local, MusicAlbumCandidateTrack candidate)
    {
        var duration = ScoreDuration(local.Duration, candidate.Duration);

        // No usable local title (untagged "Track 01"): duration is the only signal left.
        if (local.Title is null)
        {
            return duration switch
            {
                >= 1 => 0.85,
                >= 0.9 => 0.6,
                _ => 0
            };
        }

        var title = MusicTextSimilarity.Similarity(local.Title, candidate.Title);
        return duration is double d ? title * (0.7 + 0.3 * d) : title;
    }

    private static double? ScoreDuration(TimeSpan? local, TimeSpan? candidate)
    {
        if (local is not { } l || candidate is not { } c)
            return null;

        var seconds = Math.Abs((l - c).TotalSeconds);
        return seconds switch
        {
            <= 3 => 1,
            <= 10 => 0.9,
            <= 30 => 0.6,
            _ => 0.3
        };
    }

    private static void Accumulate(double? part, double weight, ref double weighted, ref double weights)
    {
        if (part is not double value)
            return;

        weighted += value * weight;
        weights += weight;
    }
}
