using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Helpers;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Commands.RepairMediaTmdbIds;

/// <summary>
/// Puts the TMDb number in place of a TMDb id that is not one. Earlier versions stored the IMDb
/// id a series or a movie was read under as its TMDb id ("tt..."): such a title never matches
/// the titles TMDb lists, so Discover, Trakt and requests take it for one the server lacks.
/// Safe to run again: only ids that are still wrong are looked at.
/// </summary>
/// <param name="Limit">Movies and series looked up at TMDb in one run; the rest wait for the next.</param>
/// <param name="PauseMilliseconds">Wait between two lookups, to spare TMDb.</param>
public record RepairMediaTmdbIdsCommand(int Limit = 1000, int PauseMilliseconds = 250) : IRequest<int>;

public class RepairMediaTmdbIdsCommandHandler(
    IApplicationDbContext context,
    ITmdbIdFinder tmdbIdFinder,
    ILogger<RepairMediaTmdbIdsCommandHandler> logger)
    : IRequestHandler<RepairMediaTmdbIdsCommand, int>
{
    private const int MaxFailuresInARow = 3;

    /// <summary>True when some movie, series, season or episode holds a TMDb id that is not a TMDb number.</summary>
    public static async Task<bool> AnyToRepairAsync(IApplicationDbContext context, CancellationToken cancellationToken = default)
    {
        var values = await TmdbValuesQuery(context).Select(e => e.Value).ToListAsync(cancellationToken);
        return values.Any(v => !MediaExternalIdRules.IsTmdbId(v));
    }

    public async Task<int> Handle(RepairMediaTmdbIdsCommand request, CancellationToken cancellationToken)
    {
        var broken = (await TmdbValuesQuery(context)
                .Select(e => new { e.Id, e.Value, MediaId = e.MediaId!.Value })
                .ToListAsync(cancellationToken))
            .Where(e => !MediaExternalIdRules.IsTmdbId(e.Value))
            .ToList();
        if (broken.Count == 0)
            return 0;

        var mediaIds = broken.Select(b => b.MediaId).Distinct().ToList();
        var medias = await context.Medias
            .Include(m => m.ExternalIds)
            .Where(m => mediaIds.Contains(m.Id))
            .ToListAsync(cancellationToken);

        var repaired = 0;
        var lookups = 0;
        var failuresInARow = 0;
        foreach (var media in medias.OrderBy(m => m.Id))
        {
            var wrong = media.ExternalIds
                .Where(e => e.ProviderName == MediaExternalIdRules.TmdbProviderName && !MediaExternalIdRules.IsTmdbId(e.Value))
                .ToList();
            if (wrong.Count == 0)
                continue;

            if (media.IsFieldLocked(nameof(BaseMedia.ExternalIds)))
            {
                logger.LogInformation(
                    "Left the TMDb id {Value} of media {MediaId}: its ids are locked",
                    wrong[0].Value,
                    media.Id);
                continue;
            }

            // A season or an episode is looked up again by its series at the next refresh: the
            // wrong id is only dropped, which costs no call to TMDb.
            if (media is not (Movie or Serie)
                || media.ExternalIds.Any(e => e.ProviderName == MediaExternalIdRules.TmdbProviderName && MediaExternalIdRules.IsTmdbId(e.Value)))
            {
                Drop(media, wrong);
                await context.SaveChangesAsync(cancellationToken);
                repaired++;
                continue;
            }

            if (lookups >= request.Limit)
                continue;
            if (lookups > 0 && request.PauseMilliseconds > 0)
                await Task.Delay(request.PauseMilliseconds, cancellationToken);
            lookups++;

            var mediaType = media is Movie ? MediaType.Movie : MediaType.Serie;
            string? tmdbId;
            try
            {
                tmdbId = await FindTmdbIdAsync(media, mediaType, wrong, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not ask TMDb for the id of media {MediaId}; it is tried again at the next start", media.Id);
                if (++failuresInARow >= MaxFailuresInARow)
                {
                    logger.LogWarning("TMDb does not answer: the repair of TMDb ids stops until the next start");
                    break;
                }

                continue;
            }

            failuresInARow = 0;

            if (tmdbId is null)
            {
                Drop(media, wrong);
                await context.SaveChangesAsync(cancellationToken);
                repaired++;
                logger.LogInformation(
                    "Dropped the TMDb id {Value} of {MediaType} {MediaId}: TMDb knows no title for its ids",
                    wrong[0].Value,
                    mediaType,
                    media.Id);
                continue;
            }

            var holder = await HolderOfAsync(mediaType, tmdbId, media.Id, cancellationToken);
            if (holder is not null)
            {
                logger.LogWarning(
                    "Left the TMDb id {Value} of {MediaType} {MediaId}: TMDb number {TmdbId} is already the id of media {OtherMediaId}",
                    wrong[0].Value,
                    mediaType,
                    media.Id,
                    tmdbId,
                    holder.Value);
                continue;
            }

            var previous = wrong[0].Value;
            wrong[0].Value = tmdbId;
            Drop(media, wrong.Skip(1));
            await context.SaveChangesAsync(cancellationToken);
            repaired++;
            logger.LogInformation(
                "Repaired the TMDb id of {MediaType} {MediaId}: {Previous} is now {TmdbId}",
                mediaType,
                media.Id,
                previous,
                tmdbId);
        }

        if (repaired > 0)
            logger.LogInformation("Repaired {Count} TMDb ids that were not TMDb numbers", repaired);
        return repaired;
    }

    private static IQueryable<ExternalId> TmdbValuesQuery(IApplicationDbContext context) =>
        context.ExternalIds.Where(e =>
            e.ProviderName == MediaExternalIdRules.TmdbProviderName
            && e.MediaId != null
            && (e.Media is Movie || e.Media is Serie || e.Media is SerieSeason || e.Media is SerieEpisode));

    // The IMDb id first, then the TheTVDB id of a series, then the wrong value itself when it
    // is an IMDb id: the first that TMDb knows gives the number.
    private async Task<string?> FindTmdbIdAsync(
        BaseMedia media,
        MediaType mediaType,
        IReadOnlyList<ExternalId> wrong,
        CancellationToken cancellationToken)
    {
        var candidates = new List<(string ProviderName, string Value)>();
        foreach (var id in media.ExternalIds.Where(e => e.ProviderName is "imdb" or "tvdb").OrderBy(e => e.ProviderName))
            candidates.Add((id.ProviderName, id.Value.Trim()));
        foreach (var id in wrong)
        {
            var value = id.Value.Trim();
            if (value.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
                candidates.Add(("imdb", value));
        }

        foreach (var (providerName, value) in candidates.Distinct())
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;

            var found = await tmdbIdFinder.FindAsync(mediaType, providerName, value, cancellationToken);
            if (MediaExternalIdRules.IsTmdbId(found))
                return found;
        }

        return null;
    }

    private async Task<Guid?> HolderOfAsync(MediaType mediaType, string tmdbId, Guid mediaId, CancellationToken cancellationToken)
    {
        var query = context.ExternalIds.Where(e =>
            e.ProviderName == MediaExternalIdRules.TmdbProviderName
            && e.Value == tmdbId
            && e.MediaId != null
            && e.MediaId != mediaId);
        query = mediaType == MediaType.Movie
            ? query.Where(e => e.Media is Movie)
            : query.Where(e => e.Media is Serie);
        return await query.Select(e => e.MediaId).FirstOrDefaultAsync(cancellationToken);
    }

    private void Drop(BaseMedia media, IEnumerable<ExternalId> ids)
    {
        foreach (var id in ids.ToList())
        {
            media.ExternalIds.Remove(id);
            context.ExternalIds.Remove(id);
        }
    }
}
