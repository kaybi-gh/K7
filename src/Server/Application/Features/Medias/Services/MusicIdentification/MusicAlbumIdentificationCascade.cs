using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// A candidate with its score and the cascade step that found it.
/// </summary>
public sealed record MusicScoredCandidate(
    MusicAlbumCandidate Candidate,
    MusicAlbumCandidateScore Score,
    MusicIdentificationSource Source);

/// <summary>
/// Result of a cascade run.
/// </summary>
public sealed record MusicAlbumCascadeOutcome(
    MusicScoredCandidate? Best,
    MusicIdentificationConfidence Confidence,
    MusicIdentificationReviewReason? ReviewReason,
    IReadOnlyList<MusicAlbumCandidateSummary> Candidates,
    bool ProviderFailed = false);

/// <summary>
/// Searches a provider for one local album, from the most reliable reading to the least,
/// and validates every candidate against the local tracks before trusting it.
/// </summary>
public sealed class MusicAlbumIdentificationCascade(
    IMusicAlbumCandidateProvider provider,
    ILogger logger)
{
    /// <summary>Candidates whose tracklist is fetched per step (one provider request each).</summary>
    private const int TracklistFetchesPerStep = 2;

    /// <summary>Hard cap of tracklist fetches for one album, all steps included.</summary>
    private const int MaxTracklistFetches = 6;

    /// <summary>Tracks used by the track-title step.</summary>
    private const int ProbeTrackCount = 3;

    /// <summary>A candidate must look at least this plausible on names to deserve a tracklist fetch.</summary>
    private const double MinimumPreliminaryScore = 0.15;

    private const int ReviewCandidateCount = 5;

    private readonly Dictionary<string, IReadOnlyList<MusicAlbumCandidateTrack>> _tracklists =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, MusicScoredCandidate> _scored = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _sentQueries = new(StringComparer.Ordinal);
    private int _tracklistFetches;
    private bool _providerFailed;

    public async Task<MusicAlbumCascadeOutcome> RunAsync(
        MusicAlbumLocalEvidence evidence,
        CancellationToken cancellationToken = default)
    {
        foreach (var (source, query) in MusicAlbumSearchPlanner.Plan(evidence))
        {
            var key = $"{query.Exact}|{MusicTextSimilarity.Normalize(query.Album)}|{MusicTextSimilarity.Normalize(query.Artist)}|{query.ArtistExternalId}";
            if (!_sentQueries.Add(key))
                continue;

            var candidates = await SafeAsync(
                () => provider.SearchAlbumCandidatesAsync(query, cancellationToken),
                "album search");
            if (await EvaluateAsync(evidence, candidates, source, cancellationToken))
                return BuildOutcome(evidence);
        }

        var byTracks = await SearchByTrackTitlesAsync(evidence, cancellationToken);
        await EvaluateAsync(evidence, byTracks, MusicIdentificationSource.TracklistSearch, cancellationToken);
        return BuildOutcome(evidence);
    }

    /// <summary>
    /// Scores the candidates of one step. Returns true when a high-confidence candidate exists,
    /// which ends the cascade.
    /// </summary>
    private async Task<bool> EvaluateAsync(
        MusicAlbumLocalEvidence evidence,
        IReadOnlyList<MusicAlbumCandidate> candidates,
        MusicIdentificationSource source,
        CancellationToken cancellationToken)
    {
        var ranked = candidates
            .Where(c => !string.IsNullOrWhiteSpace(c.ExternalId))
            .DistinctBy(CandidateKey, StringComparer.OrdinalIgnoreCase)
            .Where(c => !_scored.ContainsKey(CandidateKey(c)))
            .Select(c => (Candidate: c, Preliminary: MusicAlbumCandidateScorer.Score(evidence, c)))
            .OrderByDescending(x => x.Preliminary.Total)
            .ThenBy(x => CandidateKey(x.Candidate), StringComparer.OrdinalIgnoreCase)
            .ToList();

        // A candidate found through its track titles is checked even when the local names say
        // nothing: names are exactly what is missing in that case.
        var foundByContent = source is MusicIdentificationSource.TracklistSearch;

        var fetched = 0;
        foreach (var (candidate, preliminary) in ranked)
        {
            var scored = new MusicScoredCandidate(candidate, preliminary, source);

            var worthFetching = candidate.ReleaseId is not null
                && (foundByContent || preliminary.Total >= MinimumPreliminaryScore)
                && fetched < TracklistFetchesPerStep
                && _tracklistFetches < MaxTracklistFetches;
            if (worthFetching)
            {
                fetched++;
                var tracks = await GetTracksAsync(candidate.ReleaseId!, cancellationToken);
                if (tracks.Count > 0)
                {
                    var complete = candidate with { Tracks = tracks, TrackCount = tracks.Count };
                    scored = new MusicScoredCandidate(
                        complete,
                        MusicAlbumCandidateScorer.Score(evidence, complete),
                        source);
                }
            }

            _scored[CandidateKey(candidate)] = scored;
        }

        return BestConfidence() == MusicIdentificationConfidence.High;
    }

    private async Task<IReadOnlyList<MusicAlbumCandidate>> SearchByTrackTitlesAsync(
        MusicAlbumLocalEvidence evidence,
        CancellationToken cancellationToken)
    {
        // Longest titles first: "Intro" matches thousands of recordings, a long title very few.
        var probes = evidence.Tracks
            .Where(t => t.Title is { Length: >= 4 })
            .OrderByDescending(t => t.Title!.Length)
            .ThenBy(t => t.FilePath, StringComparer.OrdinalIgnoreCase)
            .Take(ProbeTrackCount)
            .ToList();
        if (probes.Count == 0)
            return [];

        var artist = evidence.IsCompilation ? null : MusicArtistNameNormalizer.PrimaryArtist(evidence.AlbumArtist);
        var votes = new List<IReadOnlyList<MusicAlbumCandidate>>();
        foreach (var probe in probes)
        {
            votes.Add(await SafeAsync(
                () => provider.SearchAlbumCandidatesByTrackAsync(probe.Title!, artist, cancellationToken),
                "track search"));
        }

        return Vote(votes);
    }

    /// <summary>
    /// Keeps the releases named by the most probes. With several probes, a release named by a
    /// single one is noise (the same song sits on dozens of compilations).
    /// </summary>
    private static IReadOnlyList<MusicAlbumCandidate> Vote(List<IReadOnlyList<MusicAlbumCandidate>> votes)
    {
        var answered = votes.Count(v => v.Count > 0);
        if (answered == 0)
            return [];

        var minimumVotes = answered >= 2 ? 2 : 1;
        return votes
            .SelectMany(v => v.DistinctBy(CandidateKey, StringComparer.OrdinalIgnoreCase))
            .GroupBy(CandidateKey, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= minimumVotes)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    private async Task<IReadOnlyList<MusicAlbumCandidateTrack>> GetTracksAsync(
        string releaseId,
        CancellationToken cancellationToken)
    {
        if (_tracklists.TryGetValue(releaseId, out var cached))
            return cached;

        _tracklistFetches++;
        var tracks = await SafeAsync(
            () => provider.GetCandidateTracksAsync(releaseId, cancellationToken),
            "tracklist fetch");
        _tracklists[releaseId] = tracks;
        return tracks;
    }

    private MusicIdentificationConfidence BestConfidence() =>
        _scored.Count == 0
            ? MusicIdentificationConfidence.None
            : _scored.Values.Max(s => MusicAlbumCandidateScorer.Classify(s.Score));

    private MusicAlbumCascadeOutcome BuildOutcome(MusicAlbumLocalEvidence evidence)
    {
        var ordered = _scored.Values
            .OrderByDescending(s => MusicAlbumCandidateScorer.Classify(s.Score))
            .ThenByDescending(s => s.Score.Total)
            .ThenBy(s => CandidateKey(s.Candidate), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var best = ordered.FirstOrDefault();
        var confidence = best is null
            ? MusicIdentificationConfidence.None
            : MusicAlbumCandidateScorer.Classify(best.Score);

        MusicIdentificationReviewReason? reason = confidence switch
        {
            MusicIdentificationConfidence.High => null,
            _ when evidence.TagsAndFolderDisagree => MusicIdentificationReviewReason.TagsAndFolderDisagree,
            MusicIdentificationConfidence.Medium => MusicIdentificationReviewReason.UnconfirmedMatch,
            MusicIdentificationConfidence.Low => MusicIdentificationReviewReason.AmbiguousMatch,
            _ => MusicIdentificationReviewReason.NoMatch
        };

        var summaries = ordered
            .Take(ReviewCandidateCount)
            .Select(s => new MusicAlbumCandidateSummary
            {
                ExternalId = s.Candidate.ExternalId,
                ReleaseId = s.Candidate.ReleaseId,
                Title = s.Candidate.Title,
                ArtistName = s.Candidate.ArtistName,
                Year = s.Candidate.Year,
                TrackCount = s.Candidate.TrackCount,
                Score = Math.Round(s.Score.Total, 3),
                Source = s.Source
            })
            .ToList();

        return new MusicAlbumCascadeOutcome(best, confidence, reason, summaries, _providerFailed);
    }

    private static string CandidateKey(MusicAlbumCandidate candidate) =>
        candidate.ReleaseId ?? candidate.ExternalId;

    /// <summary>
    /// A failing provider call ends its own step, not the identification: the album then stays
    /// local and lands in the review queue instead of failing the whole media creation.
    /// </summary>
    private async Task<IReadOnlyList<T>> SafeAsync<T>(Func<Task<IReadOnlyList<T>>> call, string step)
    {
        try
        {
            return await call() ?? [];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Music identification step {Step} failed on provider {Provider}", step, provider.ProviderName);
            _providerFailed = true;
            return [];
        }
    }
}

/// <summary>
/// Orders the album searches of the cascade for one local album.
/// </summary>
public static class MusicAlbumSearchPlanner
{
    public static IReadOnlyList<(MusicIdentificationSource Source, MusicAlbumSearchQuery Query)> Plan(
        MusicAlbumLocalEvidence evidence)
    {
        var plan = new List<(MusicIdentificationSource, MusicAlbumSearchQuery)>();
        var artist = evidence.TagAlbumArtist ?? evidence.AlbumArtist;

        // 1. What the tags agree on, searched as written.
        if (evidence.TagAlbum is not null)
        {
            plan.Add((MusicIdentificationSource.TagSearch, new MusicAlbumSearchQuery
            {
                Album = evidence.TagAlbum,
                Artist = artist,
                ArtistExternalId = evidence.MusicBrainzAlbumArtistId,
                Exact = true
            }));
        }

        // 2. Same names without editions, brackets or featured artists, then without the artist.
        var album = evidence.TagAlbum ?? evidence.AlbumName;
        if (album is not null)
        {
            var strippedAlbum = MusicTextSimilarity.StripDecorations(album);
            var primaryArtist = MusicArtistNameNormalizer.PrimaryArtist(artist);
            plan.Add((MusicIdentificationSource.RelaxedSearch, new MusicAlbumSearchQuery
            {
                Album = strippedAlbum,
                Artist = primaryArtist,
                Exact = false
            }));

            if (primaryArtist is not null)
            {
                plan.Add((MusicIdentificationSource.RelaxedSearch, new MusicAlbumSearchQuery
                {
                    Album = strippedAlbum,
                    Exact = false
                }));
            }
        }

        // 3. What the folders say, including the "Artist - Album" single-folder layout.
        if (evidence.FolderAlbum is not null)
        {
            plan.Add((MusicIdentificationSource.FolderSearch, new MusicAlbumSearchQuery
            {
                Album = MusicTextSimilarity.StripDecorations(evidence.FolderAlbum),
                Artist = evidence.FolderArtist,
                Exact = false
            }));

            if (evidence.FolderArtist is null && SplitArtistAndAlbum(evidence.FolderAlbum) is { } split)
            {
                plan.Add((MusicIdentificationSource.FolderSearch, new MusicAlbumSearchQuery
                {
                    Album = MusicTextSimilarity.StripDecorations(split.Album),
                    Artist = split.Artist,
                    Exact = false
                }));
            }
        }

        return plan;
    }

    /// <summary>
    /// Splits "Artist - Album" and "Artist - 2004 - Album". Null when the name has no " - ".
    /// </summary>
    public static (string Artist, string Album)? SplitArtistAndAlbum(string folderName) =>
        SplitArtistAlbumAndYear(folderName) is { } split ? (split.Artist, split.Album) : null;

    /// <summary>
    /// Same split, with the year when the name carries one between artist and album.
    /// </summary>
    public static (string Artist, string Album, int? Year)? SplitArtistAlbumAndYear(string folderName)
    {
        var parts = folderName.Split(" - ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return null;

        int? year = null;
        var albumParts = new List<string>();
        foreach (var part in parts.Skip(1))
        {
            if (part.Length == 4 && int.TryParse(part, out var parsed) && parsed is > 1900 and < 2200)
                year ??= parsed;
            else
                albumParts.Add(part);
        }

        if (albumParts.Count == 0)
            return null;

        return (parts[0], string.Join(" - ", albumParts), year);
    }
}
