using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.GenerateEpisodeStillFromSource;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Domain.Helpers;
using K7.Server.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Application.Features.Medias.Commands.EnrichSerieTmdbSupplemental;

public record EnrichSerieTmdbSupplementalCommand : IRequest
{
    public required Guid MediaId { get; init; }
    public required string Language { get; init; }
    public required string FallbackLanguage { get; init; }

    /// <summary>
    /// Take the backdrop of TMDb over the one of TheTVDB, which seldom has any in 4K. For libraries
    /// in auto mode, where TheTVDB was chosen for its numbering and not for its pictures.
    /// </summary>
    public bool PreferTmdbBackdrop { get; init; }
}

public class EnrichSerieTmdbSupplementalCommandHandler(
    IApplicationDbContext context,
    IServiceProvider serviceProvider,
    ISender sender,
    SerieSupplementalCastEnrichmentService supplementalCastEnrichmentService)
    : IRequestHandler<EnrichSerieTmdbSupplementalCommand>
{
    private readonly IApplicationDbContext _context = context;
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly ISender _sender = sender;
    private readonly SerieSupplementalCastEnrichmentService _supplementalCastEnrichmentService = supplementalCastEnrichmentService;

    public async Task Handle(EnrichSerieTmdbSupplementalCommand request, CancellationToken cancellationToken)
    {
        var serie = await _context.Medias
            .OfType<Serie>()
            .Include(s => s.ExternalIds)
            .Include(s => s.PersonRoles)
                .ThenInclude(pr => pr.Person)
                    .ThenInclude(p => p.ExternalIds)
            .Include(s => s.PersonRoles)
                .ThenInclude(pr => pr.Person)
                    .ThenInclude(p => p.PortraitPicture)
            .Include(s => s.PersonRoles)
                .ThenInclude(pr => pr.PortraitPicture)
            .Include(s => s.Ratings)
            .Include(s => s.Pictures)
            .FirstOrDefaultAsync(s => s.Id == request.MediaId, cancellationToken);
        Guard.Against.NotFound(request.MediaId, serie);

        await _context.Entry(serie).Collection(s => s.Seasons).Query()
            .Include(s => s.ExternalIds)
            .Include(s => s.Episodes).ThenInclude(e => e.ExternalIds)
            .Include(s => s.Episodes).ThenInclude(e => e.Pictures)
            .Include(s => s.Episodes).ThenInclude(e => e.Ratings)
            .Include(s => s.Episodes).ThenInclude(e => e.PersonRoles)
                .ThenInclude(pr => pr.PortraitPicture!)
                    .ThenInclude(p => p.Variants)
            .LoadAsync(cancellationToken);

        var tmdbSerieProvider = _serviceProvider.GetKeyedService<ISerieMetadataProvider>("tmdb");
        if (tmdbSerieProvider is null)
            return;

        var supplementalSerieMetadata = await SupplementalEpisodeMetadataResolver.TryFetchTmdbSerieMetadataAsync(
            tmdbSerieProvider,
            serie,
            request.Language,
            request.FallbackLanguage,
            cancellationToken);

        SupplementalEpisodeMetadataResolver.MergeMetadataProviderRatings(
            serie,
            supplementalSerieMetadata?.Ratings);

        if (request.PreferTmdbBackdrop)
            serie.ApplySupplementalBackdrop(supplementalSerieMetadata?.Pictures);

        // TheTVDB often knows no TMDb id: keep the one TMDb answered with, so the series is
        // found again in lists read at TMDb (Discover, Trakt, requests).
        var supplementalTmdbId = supplementalSerieMetadata?.ExternalIds
            .FirstOrDefault(e => e.ProviderName == MediaExternalIdRules.TmdbProviderName)?.Value;
        if (supplementalTmdbId is not null && !serie.IsFieldLocked(nameof(Serie.ExternalIds)))
            MediaExternalIdRules.Merge(serie.ExternalIds, MediaExternalIdRules.TmdbProviderName, supplementalTmdbId, serie.Id);

        if (!serie.IsFieldLocked(nameof(Serie.PersonRoles))
            && supplementalSerieMetadata?.PersonRoles is { Count: > 0 })
        {
            await _supplementalCastEnrichmentService.EnrichFromSupplementalAsync(
                serie,
                supplementalSerieMetadata.PersonRoles.ToList(),
                request.Language,
                cancellationToken);
        }

        foreach (var season in serie.Seasons)
        {
            foreach (var episode in season.Episodes)
            {
                var needsTitle = string.IsNullOrWhiteSpace(episode.Title)
                    || episode.Title.StartsWith("Episode ", StringComparison.OrdinalIgnoreCase);
                var needsOverview = string.IsNullOrWhiteSpace(episode.Overview);
                var needsStill = NeedsHdEpisodeStill(episode);
                var needsRatings = !episode.Ratings.OfType<MetadataProviderRating>().Any();
                var needsCast = !episode.IsFieldLocked(nameof(SerieEpisode.PersonRoles))
                    && episode.PersonRoles.Count == 0;

                if (!needsTitle && !needsOverview && !needsStill && !needsRatings && !needsCast)
                    continue;

                var supplementalMetadata = await SupplementalEpisodeMetadataResolver.TryFetchTmdbEpisodeMetadataAsync(
                    tmdbSerieProvider,
                    serie,
                    season.SeasonNumber,
                    episode.EpisodeNumber,
                    request.Language,
                    request.FallbackLanguage,
                    cancellationToken);

                if (supplementalMetadata is null)
                {
                    if (needsStill)
                        await TryQueueEpisodeStillFromSourceFallbackAsync(episode, cancellationToken);
                    continue;
                }

                if (needsTitle && !string.IsNullOrWhiteSpace(supplementalMetadata.Title)
                    && !episode.IsFieldLocked(nameof(SerieEpisode.Title)))
                {
                    episode.Title = supplementalMetadata.Title;
                    episode.SortTitle = supplementalMetadata.SortTitle ?? MediaSortTitleHelper.Compute(supplementalMetadata.Title);
                }

                if (needsOverview && !string.IsNullOrWhiteSpace(supplementalMetadata.Overview)
                    && !episode.IsFieldLocked(nameof(SerieEpisode.Overview)))
                {
                    episode.Overview = supplementalMetadata.Overview;
                }

                if (needsRatings)
                {
                    SupplementalEpisodeMetadataResolver.MergeMetadataProviderRatings(
                        episode,
                        supplementalMetadata.Ratings);
                }

                if (needsCast && supplementalMetadata.PersonRoles.Count > 0)
                {
                    await _supplementalCastEnrichmentService.ApplyEpisodePersonRolesAsync(
                        episode,
                        supplementalMetadata.PersonRoles.ToList(),
                        cancellationToken);
                }

                SupplementalEpisodeMetadataResolver.MergeSupplementalExternalIds(
                    episode,
                    supplementalMetadata.ExternalIds);

                var stillImageUrl = supplementalMetadata.StillImageUrl;
                if (needsStill
                    && !string.IsNullOrEmpty(stillImageUrl)
                    && MetadataImageUrlHelper.TryCreateRemoteUri(stillImageUrl, out var stillUri))
                {
                    var stillPicture = new MetadataPicture
                    {
                        OriginalRemoteUri = stillUri,
                        Type = MetadataPictureType.Still
                    };
                    stillPicture.AddDomainEvent(new MetadataPictureCreatedEvent(stillPicture));

                    episode.RemovePicturesOfType(MetadataPictureType.Still);
                    episode.Pictures.Add(stillPicture);
                }
                else if (needsStill && string.IsNullOrWhiteSpace(supplementalMetadata.StillImageUrl))
                {
                    await TryQueueEpisodeStillFromSourceFallbackAsync(episode, cancellationToken);
                }
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    private static bool NeedsHdEpisodeStill(SerieEpisode episode)
    {
        if (episode.IsPictureTypeLocked(MetadataPictureType.Still))
            return false;

        var still = episode.Pictures.FirstOrDefault(p => p.Type == MetadataPictureType.Still);
        if (still is null)
            return true;

        return MetadataImageUrlHelper.ShouldReplaceEpisodeStillWithHdAlternate(
            still.OriginalWidth,
            still.OriginalHeight,
            still.OriginalRemoteUri);
    }

    private async Task TryQueueEpisodeStillFromSourceFallbackAsync(
        SerieEpisode episode,
        CancellationToken cancellationToken)
    {
        if (episode.Pictures.Any(picture => picture.Type == MetadataPictureType.Still))
            return;

        var hasIndexedVideo = await _context.IndexedFiles
            .AnyAsync(
                file => file.MediaId == episode.Id && file.FileMetadata is VideoFileMetadata,
                cancellationToken);

        if (!hasIndexedVideo)
            return;

        await _sender.Send(new CreateBackgroundTaskCommand
        {
            Request = new GenerateEpisodeStillFromSourceCommand { MediaId = episode.Id },
            TargetEntityId = episode.Id,
            TargetEntityTypeName = nameof(SerieEpisode),
            Lane = BackgroundTaskLane.ImageExtract,
            WorkClass = BackgroundTaskWorkClass.Polish,
            TriggeredBy = BackgroundTaskTriggeredBy.System,
            MaxAttempts = 2
        }, cancellationToken);
    }
}
