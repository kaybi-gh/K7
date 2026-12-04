using K7.Server.Application.Common;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Services;

public sealed record MusicAlbumIdentityMatch(
    string ProviderName,
    string ExternalId,
    string? ArtistMusicBrainzId,
    string? PreferredReleaseId);

/// <summary>
/// Resolves MusicBrainz album identity from embedded tag MBIDs first, then provider search.
/// </summary>
public class MusicMetadataIdentityService(
    IServiceProvider serviceProvider,
    ILogger<MusicMetadataIdentityService> logger)
{
    public async Task<MusicAlbumIdentityMatch?> ResolveAlbumAsync(
        MediaIdentification identification,
        string? libraryProviderName,
        string? language,
        string? fallbackLanguage,
        CancellationToken cancellationToken = default)
    {
        var providerName = MetadataProviderHostMapper.NormalizeProviderName(libraryProviderName);
        if (string.IsNullOrWhiteSpace(providerName)
            || string.Equals(providerName, MetadataProviderNames.Auto, StringComparison.OrdinalIgnoreCase))
            providerName = MetadataProviderNames.MusicBrainz;

        var artistMbid = FirstNonEmpty(
            identification.MusicBrainzAlbumArtistId,
            identification.MusicBrainzArtistId);

        if (!string.IsNullOrWhiteSpace(identification.MusicBrainzReleaseGroupId))
        {
            return new MusicAlbumIdentityMatch(
                providerName,
                identification.MusicBrainzReleaseGroupId.Trim(),
                artistMbid,
                FirstNonEmpty(identification.MusicBrainzReleaseId));
        }

        var searchIdentification = CloneIdentification(identification);
        if (!string.IsNullOrWhiteSpace(artistMbid))
            searchIdentification.MusicBrainzAlbumArtistId = artistMbid;

        var externalId = await SearchProviderAsync(
            searchIdentification,
            providerName,
            language,
            fallbackLanguage,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(externalId))
        {
            logger.LogDebug(
                "Music identity search returned no match for album {Album} / artist {Artist}",
                identification.AlbumName ?? identification.Title,
                identification.ArtistName);
            return null;
        }

        // Search may stamp MusicBrainzReleaseId when layout hints picked a concrete release.
        return new MusicAlbumIdentityMatch(
            providerName,
            externalId,
            artistMbid,
            FirstNonEmpty(identification.MusicBrainzReleaseId, searchIdentification.MusicBrainzReleaseId));
    }

    /// <summary>
    /// Runs the identification cascade for one local album and scores every candidate on content.
    /// Steps, most reliable first: embedded ids, exact tag search, relaxed search, folder names,
    /// track titles. Stops at the first high-confidence candidate.
    /// </summary>
    /// <param name="evidence">Consensus of the album files (tags and folder readings).</param>
    /// <param name="identification">Legacy identification, used for embedded ids and as fallback search input.</param>
    /// <param name="libraryProviderName">Metadata provider of the library.</param>
    /// <param name="language">Library metadata language.</param>
    /// <param name="fallbackLanguage">Library fallback metadata language.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<MusicAlbumIdentityResolution> ResolveAlbumAsync(
        MusicAlbumLocalEvidence evidence,
        MediaIdentification identification,
        string? libraryProviderName,
        string? language,
        string? fallbackLanguage,
        CancellationToken cancellationToken = default)
    {
        var providerName = MetadataProviderHostMapper.NormalizeProviderName(libraryProviderName);
        if (string.IsNullOrWhiteSpace(providerName)
            || string.Equals(providerName, MetadataProviderNames.Auto, StringComparison.OrdinalIgnoreCase))
            providerName = MetadataProviderNames.MusicBrainz;

        var hasEmbeddedId = !string.IsNullOrWhiteSpace(identification.MusicBrainzReleaseGroupId)
            || !string.IsNullOrWhiteSpace(identification.MusicBrainzReleaseId);
        var candidateProvider = serviceProvider.GetKeyedService<IMusicAlbumCandidateProvider>(providerName);

        // Embedded ids are authoritative, and a provider that cannot list candidates keeps the
        // single-hit search it always had.
        if (hasEmbeddedId || candidateProvider is null)
        {
            var legacy = await ResolveAlbumAsync(
                identification, libraryProviderName, language, fallbackLanguage, cancellationToken);
            if (legacy is not null || candidateProvider is null)
            {
                return new MusicAlbumIdentityResolution
                {
                    Match = legacy,
                    Confidence = hasEmbeddedId && legacy is not null
                        ? MusicIdentificationConfidence.High
                        : null,
                    Source = legacy is null
                        ? MusicIdentificationSource.None
                        : hasEmbeddedId ? MusicIdentificationSource.EmbeddedId : MusicIdentificationSource.TagSearch
                };
            }
        }

        var cascade = new MusicAlbumIdentificationCascade(candidateProvider, logger);
        var outcome = await cascade.RunAsync(evidence, cancellationToken);

        var artistMbid = FirstNonEmpty(
            identification.MusicBrainzAlbumArtistId,
            identification.MusicBrainzArtistId,
            outcome.Best?.Candidate.ArtistExternalId);

        var match = outcome.Best is { } best
                    && outcome.Confidence is MusicIdentificationConfidence.High or MusicIdentificationConfidence.Medium
            ? new MusicAlbumIdentityMatch(
                providerName,
                best.Candidate.ExternalId,
                // A medium match must not rename the local artist through its provider id.
                outcome.Confidence is MusicIdentificationConfidence.High ? artistMbid : null,
                PreferredReleaseOf(best.Candidate, evidence))
            : null;

        return new MusicAlbumIdentityResolution
        {
            Match = match,
            Confidence = outcome.Confidence,
            Source = match is null ? MusicIdentificationSource.None : outcome.Best!.Source,
            Score = outcome.Best?.Score.Total,
            ReviewReason = outcome.ReviewReason,
            Candidates = outcome.Candidates,
            ProviderFailed = outcome.ProviderFailed
        };
    }

    /// <summary>
    /// The search hit is one edition among those of its album. It is kept as the edition to load
    /// only when it has exactly the local track and disc counts. Otherwise the choice is left to
    /// the metadata refresh, which picks the edition closest to the files on disk (a standard
    /// edition for 11 files, not the deluxe one the search happened to return).
    /// </summary>
    private static string? PreferredReleaseOf(MusicAlbumCandidate candidate, MusicAlbumLocalEvidence evidence)
    {
        var candidateTracks = candidate.Tracks?.Count ?? candidate.TrackCount;
        if (candidateTracks != evidence.Tracks.Count)
            return null;

        var candidateDiscs = candidate.Tracks is { Count: > 0 } tracks
            ? tracks.Select(t => MusicAlbumTrackMatchHelper.NormalizeDisc(t.DiscNumber)).Distinct().Count()
            : candidate.DiscCount;
        return candidateDiscs is null || candidateDiscs == evidence.DiscCount ? candidate.ReleaseId : null;
    }

    public async Task<string?> ResolveArtistIdAsync(
        string? artistName,
        string? knownMusicBrainzId,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(knownMusicBrainzId))
            return knownMusicBrainzId.Trim();

        if (string.IsNullOrWhiteSpace(artistName))
            return null;

        var providers = serviceProvider.GetServices<IMusicArtistMetadataProvider>();
        var mb = providers.FirstOrDefault(p =>
            string.Equals(p.ProviderName, MetadataProviderNames.MusicBrainz, StringComparison.OrdinalIgnoreCase));
        if (mb is null)
            return null;

        var details = await mb.SearchByNameAsync(artistName, language, cancellationToken);
        return details?.MusicBrainzArtistId;
    }

    private async Task<string?> SearchProviderAsync(
        MediaIdentification identification,
        string providerName,
        string? language,
        string? fallbackLanguage,
        CancellationToken cancellationToken)
    {
        try
        {
            var provider = serviceProvider.GetRequiredKeyedService<IMetadataProvider<ExternalMusicAlbumMetadata>>(providerName);
            return await provider.SearchAsync(identification, language, fallbackLanguage, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Music identity provider {Provider} search failed", providerName);
            return null;
        }
    }

    private static MediaIdentification CloneIdentification(MediaIdentification source) =>
        new(source.Title)
        {
            AlbumName = source.AlbumName,
            ArtistName = source.ArtistName,
            ReleaseYear = source.ReleaseYear,
            TrackNumber = source.TrackNumber,
            DiscNumber = source.DiscNumber,
            MusicBrainzReleaseId = source.MusicBrainzReleaseId,
            MusicBrainzReleaseGroupId = source.MusicBrainzReleaseGroupId,
            MusicBrainzArtistId = source.MusicBrainzArtistId,
            MusicBrainzAlbumArtistId = source.MusicBrainzAlbumArtistId,
            MusicBrainzRecordingId = source.MusicBrainzRecordingId,
            ExpectedTrackCount = source.ExpectedTrackCount,
            ExpectedDiscCount = source.ExpectedDiscCount,
            ProviderName = source.ProviderName,
            ProviderExternalId = source.ProviderExternalId
        };

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
