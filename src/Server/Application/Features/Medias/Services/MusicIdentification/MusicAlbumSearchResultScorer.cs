using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Extensions;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using K7.Shared.Dtos.Entities.Metadatas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Scores the results of a manual album search against the files of the album being
/// re-identified, with the scorer the automatic identification uses. The score tells the
/// administrator which result holds the same tracks, not only the same name.
/// </summary>
public class MusicAlbumSearchResultScorer(
    IApplicationDbContext context,
    IAudioTagReader audioTagReader,
    IServiceProvider serviceProvider,
    ILogger<MusicAlbumSearchResultScorer> logger)
{
    /// <summary>
    /// Tracklists fetched per search. Each one is a paced provider request: the results past
    /// this count stay without a score.
    /// </summary>
    public const int MaxScoredResults = 6;

    /// <summary>
    /// Returns the results with their score, best match first. Results that could not be scored
    /// follow in their original order. Returns the input unchanged when the album has no local file.
    /// </summary>
    public async Task<IReadOnlyList<MetadataSearchResult>> ScoreAsync(
        Guid albumId,
        IReadOnlyList<MetadataSearchResult> results,
        CancellationToken cancellationToken = default)
    {
        if (results.Count == 0)
            return results;

        var evidence = await BuildEvidenceAsync(albumId, cancellationToken);
        if (evidence is null)
            return results;

        var scored = new List<MetadataSearchResult>(results.Count);
        var fetched = 0;
        foreach (var result in results)
        {
            if (fetched >= MaxScoredResults || string.IsNullOrWhiteSpace(result.ReleaseId))
            {
                scored.Add(result);
                continue;
            }

            var provider = serviceProvider.GetKeyedService<IMusicAlbumCandidateProvider>(result.Provider);
            if (provider is null)
            {
                scored.Add(result);
                continue;
            }

            fetched++;
            scored.Add(await ScoreResultAsync(provider, evidence, result, cancellationToken));
        }

        // Stable: unscored results keep the provider order, after the scored ones.
        return scored
            .Select((result, index) => (result, index))
            .OrderByDescending(x => x.result.MatchScore.HasValue)
            .ThenByDescending(x => x.result.MatchScore ?? 0)
            .ThenBy(x => x.index)
            .Select(x => x.result)
            .ToList();
    }

    private async Task<MetadataSearchResult> ScoreResultAsync(
        IMusicAlbumCandidateProvider provider,
        MusicAlbumLocalEvidence evidence,
        MetadataSearchResult result,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<MusicAlbumCandidateTrack> tracks;
        try
        {
            tracks = await provider.GetCandidateTracksAsync(result.ReleaseId!, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Tracklist of release {ReleaseId} could not be fetched for scoring", result.ReleaseId);
            return result;
        }

        // No tracklist, no score: names alone say nothing the result title does not already show.
        if (tracks.Count == 0)
            return result;

        var candidate = new MusicAlbumCandidate
        {
            ExternalId = result.ExternalId,
            ReleaseId = result.ReleaseId,
            Title = result.ReleaseTitle ?? result.Title,
            ArtistName = result.ArtistName,
            Year = result.Year,
            TrackCount = tracks.Count,
            Tracks = tracks
        };

        return result with
        {
            TrackCount = tracks.Count,
            MatchScore = Math.Round(MusicAlbumCandidateScorer.Score(evidence, candidate).Total, 2)
        };
    }

    private async Task<MusicAlbumLocalEvidence?> BuildEvidenceAsync(Guid albumId, CancellationToken cancellationToken)
    {
        var trackIds = context.Medias
            .OfType<MusicTrack>()
            .Where(t => t.AlbumId == albumId)
            .Select(t => t.Id);
        var indexedFiles = await context.IndexedFiles
            .AsNoTracking()
            .Where(f => f.MediaId != null && trackIds.Contains(f.MediaId.Value))
            .ToListAsync(cancellationToken);

        if (indexedFiles.Count == 0)
            return null;

        var libraryIds = indexedFiles.Select(f => f.LibraryId).Distinct().ToList();
        var libraries = await context.Libraries
            .AsNoTracking()
            .Where(l => libraryIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        var files = new List<MusicFileEvidence>(indexedFiles.Count);
        foreach (var indexedFile in indexedFiles)
        {
            libraries.TryGetValue(indexedFile.LibraryId, out var library);
            files.Add(MusicFileEvidence.Create(
                indexedFile.Id,
                indexedFile.Path,
                indexedFile.Name,
                indexedFile.ParentDirectory,
                library?.RootPath,
                TryParsePath(indexedFile, library),
                audioTagReader.ReadTags(indexedFile.Path, includeCoverArt: false)));
        }

        return MusicAlbumGrouper.BuildEvidence(files);
    }

    private static MediaIdentification? TryParsePath(IndexedFile indexedFile, Library? library)
    {
        if (library is null
            || string.IsNullOrWhiteSpace(library.RootPath)
            || string.IsNullOrWhiteSpace(indexedFile.Path))
            return null;

        try
        {
            return indexedFile.ParseMusicTrackPath(library);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
