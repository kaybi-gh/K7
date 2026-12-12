using Ardalis.GuardClauses;
using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Interfaces;
using K7.Shared.Dtos.Entities.Medias;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Queries.GetEpisodeMetadataSource;

/// <summary>
/// Where an episode reads its metadata from, with the episodes of one season of one provider
/// to choose another from: the provider and season asked, else the ones it reads now, else the
/// provider that numbers the series and the season of the episode.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetEpisodeMetadataSourceQuery(Guid EpisodeId, string? ProviderName = null, int? SeasonNumber = null)
    : IRequest<EpisodeMetadataSourceDto>;

public class GetEpisodeMetadataSourceQueryHandler(
    IApplicationDbContext context,
    IServiceProvider serviceProvider,
    ILogger<GetEpisodeMetadataSourceQueryHandler> logger)
    : IRequestHandler<GetEpisodeMetadataSourceQuery, EpisodeMetadataSourceDto>
{
    public async Task<EpisodeMetadataSourceDto> Handle(GetEpisodeMetadataSourceQuery request, CancellationToken cancellationToken)
    {
        var episode = await context.Medias
            .OfType<SerieEpisode>()
            .AsNoTracking()
            .Include(e => e.Season)
            .Include(e => e.Serie).ThenInclude(s => s.ExternalIds)
            .FirstOrDefaultAsync(e => e.Id == request.EpisodeId, cancellationToken);
        Guard.Against.NotFound(request.EpisodeId, episode);

        var serie = episode.Serie;
        var providerNames = EpisodeMetadataSourceProviders.Of(serie);
        var listedProvider = MetadataProviderNames.Normalize(
            (request.ProviderName ?? episode.MetadataProviderName ?? serie.NumberingProviderName ?? providerNames.FirstOrDefault() ?? MetadataProviderNames.Tmdb)
                .Trim()
                .ToLowerInvariant());
        var listedSeason = request.SeasonNumber ?? episode.MetadataSeasonNumber ?? episode.Season.SeasonNumber;

        var candidates = await ListCandidatesAsync(episode, serie, listedProvider, listedSeason, cancellationToken);
        var fileDuration = await context.IndexedFiles
            .AsNoTracking()
            .Where(f => f.MediaId == episode.Id && f.FileMetadata is VideoFileMetadata)
            .Select(f => ((VideoFileMetadata)f.FileMetadata!).Duration)
            .OrderByDescending(d => d)
            .FirstOrDefaultAsync(cancellationToken);

        return new EpisodeMetadataSourceDto
        {
            EpisodeId = episode.Id,
            SeasonNumber = episode.Season.SeasonNumber,
            EpisodeNumber = episode.EpisodeNumber,
            NumberingProviderName = serie.NumberingProviderName,
            ProviderNames = providerNames,
            SourceProviderName = episode.MetadataProviderName,
            SourceSeasonNumber = episode.MetadataSeasonNumber,
            SourceEpisodeNumber = episode.MetadataEpisodeNumber,
            ListedProviderName = listedProvider,
            ListedSeasonNumber = listedSeason,
            Candidates = candidates,
            FileRuntime = fileDuration > TimeSpan.Zero ? (int)Math.Round(fileDuration.TotalMinutes) : null
        };
    }

    private async Task<IReadOnlyList<EpisodeMetadataCandidateDto>> ListCandidatesAsync(
        SerieEpisode episode,
        Serie serie,
        string providerName,
        int seasonNumber,
        CancellationToken cancellationToken)
    {
        var providerId = serie.ExternalIds
            .FirstOrDefault(e => string.Equals(e.ProviderName, providerName, StringComparison.OrdinalIgnoreCase))
            ?.Value;
        var provider = serviceProvider.GetKeyedService<ISerieMetadataProvider>(providerName);
        if (provider is null || string.IsNullOrWhiteSpace(providerId))
            return [];

        var library = await MediaLibraryLinkageHelper.FindLibraryAsync(context, episode, cancellationToken)
            ?? await MediaLibraryLinkageHelper.FindLibraryAsync(context, serie, cancellationToken);
        var language = library?.MetadataLanguage ?? MetadataProviderNames.DefaultLanguage;

        try
        {
            var episodes = await provider.ListSeasonEpisodesAsync(
                providerId, seasonNumber, language, library?.MetadataFallbackLanguage, cancellationToken);
            return episodes
                .Select(e => new EpisodeMetadataCandidateDto
                {
                    SeasonNumber = e.SeasonNumber,
                    EpisodeNumber = e.EpisodeNumber,
                    Title = e.Title,
                    Runtime = e.Runtime,
                    AirDate = e.AirDate
                })
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Season {SeasonNumber} of serie {SerieId} could not be listed from {Provider}", seasonNumber, serie.Id, providerName);
            return [];
        }
    }
}

/// <summary>The providers an episode can be read from: the ones the series has an id for.</summary>
internal static class EpisodeMetadataSourceProviders
{
    private static readonly string[] _supported = [MetadataProviderNames.Tvdb, MetadataProviderNames.Tmdb];

    public static IReadOnlyList<string> Of(Serie serie) =>
        _supported
            .Where(p => serie.ExternalIds.Any(e => string.Equals(e.ProviderName, p, StringComparison.OrdinalIgnoreCase)))
            .ToList();
}
