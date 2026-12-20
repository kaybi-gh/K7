using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The follows of series (<see cref="SerieFollow"/>): starting them, reading them, and the
/// requests they make. A follow asks in the name of the account that started it, outside any
/// quota, and only while it is accepted, series requests are on and that account may ask for
/// series. Each request it makes is accepted at once and marked <see cref="MediaRequest.FromFollow"/>.
/// <list type="bullet">
/// <item><see cref="SerieFollowKind.Upcoming"/>: once a day, each season the provider dated
/// from the day the follow was accepted on, that the server has not and nobody asked for.</item>
/// <item><see cref="SerieFollowKind.Watching"/>: when an account, any account, has
/// <see cref="WatchingThreshold"/> episodes or fewer left to watch in the last season the
/// server has, the next season.</item>
/// </list>
/// A season an administrator refused is never asked for by a follow.
/// </summary>
public sealed class SerieFollowService(
    IApplicationDbContext context,
    ExternalCatalogService catalog,
    SerieSeasonService seasons,
    MediaRequestProcessor processor,
    IDiscoveryAccessService accessService,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    RequestDestinationService destinations,
    TimeProvider timeProvider,
    AccountNameResolver accountNames,
    ILogger<SerieFollowService> logger)
{
    /// <summary>The episodes left to watch in the last season that make a watching follow ask for the next one.</summary>
    public const int WatchingThreshold = 2;

    /// <summary>The follows of one series, in the order of their kind.</summary>
    public async Task<IReadOnlyList<SerieFollowDto>> ReadAsync(
        string providerName, string externalId, Guid viewerId, bool isAdministrator, CancellationToken cancellationToken = default)
    {
        var follows = await context.SerieFollows
            .AsNoTracking()
            .Where(f => f.ProviderName == providerName && f.ExternalId == externalId)
            .OrderBy(f => f.Kind)
            .ToListAsync(cancellationToken);

        // A viewer that is not an administrator reads no name but its own.
        var named = isAdministrator ? follows.Select(f => f.UserId) : follows.Where(f => f.UserId == viewerId).Select(f => f.UserId);
        var names = await accountNames.ResolveAsync(named, cancellationToken);

        return follows
            .Select(f => f.ToDto(names.GetValueOrDefault(f.UserId), isAdministrator || f.UserId == viewerId).ForViewer(viewerId, isAdministrator))
            .ToList();
    }

    /// <summary>
    /// Starts the follows of <paramref name="kinds"/> a series does not have yet, unsaved, and
    /// returns them. A kind the series already follows, whoever started it, is left as it is.
    /// </summary>
    public async Task<IReadOnlyList<SerieFollow>> AddAsync(
        Guid userId,
        string providerName,
        ExternalTitle title,
        IEnumerable<SerieFollowKind> kinds,
        MediaRequest? request,
        bool active,
        CancellationToken cancellationToken = default)
    {
        var externalId = title.ExternalId;
        var existing = (await context.SerieFollows
                .AsNoTracking()
                .Where(f => f.ProviderName == providerName && f.ExternalId == externalId)
                .Select(f => f.Kind)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var now = timeProvider.GetUtcNow();
        var added = new List<SerieFollow>();
        foreach (var kind in kinds.Distinct().Where(k => !existing.Contains(k)))
        {
            var follow = new SerieFollow
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Kind = kind,
                ProviderName = providerName,
                ExternalId = externalId,
                Title = MediaRequestProcessor.FitTitle(title.Title),
                PosterUrl = MediaRequestProcessor.FitPosterUrl(title.PosterUrl),
                IsActive = active,
                ActivatedAt = active ? now : null,
                RequestId = request?.Id,
                DestinationLibraryId = request?.DestinationLibraryId
            };
            context.SerieFollows.Add(follow);
            added.Add(follow);
        }

        return added;
    }

    /// <summary>The kinds of follow asked for by a request.</summary>
    public static IReadOnlyList<SerieFollowKind> KindsOf(bool upcoming, bool watching)
    {
        var kinds = new List<SerieFollowKind>(2);
        if (upcoming)
            kinds.Add(SerieFollowKind.Upcoming);
        if (watching)
            kinds.Add(SerieFollowKind.Watching);
        return kinds;
    }

    /// <summary>Checks every accepted follow of upcoming seasons. Returns the number of seasons it asked for.</summary>
    public async Task<int> CheckUpcomingAsync(CancellationToken cancellationToken = default)
    {
        // A daily check nobody is waiting for: its calls go after the ones of the pages.
        using var background = OutboundRateLimiter.BeginBackground();

        var follows = await context.SerieFollows
            .AsNoTracking()
            .Where(f => f.Kind == SerieFollowKind.Upcoming && f.IsActive)
            .OrderBy(f => f.Created)
            .ToListAsync(cancellationToken);

        var total = 0;
        var mayAsk = new Dictionary<Guid, bool>();
        foreach (var follow in follows)
        {
            if (!await MayAskAsync(follow.UserId, mayAsk, cancellationToken))
                continue;

            try
            {
                total += await CheckUpcomingAsync(follow, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "The seasons of followed series {ExternalId} could not be checked", follow.ExternalId);
            }
        }

        if (total > 0)
            logger.LogInformation("{Count} upcoming seasons of followed series were asked for", total);

        return total;
    }

    /// <summary>
    /// An account watched episodes of a series of the catalog. When it has few left in the last
    /// season the server has and the series is followed while watched, the next season is asked
    /// for. Returns the request made, or null. Never throws but on cancellation: watching must
    /// never fail because of a follow.
    /// </summary>
    public async Task<MediaRequest?> OnWatchedAsync(Guid userId, Guid serieId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await CheckWatchingAsync(userId, serieId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The watching follow of series {SerieId} could not be checked", serieId);
            return null;
        }
    }

    private async Task<MediaRequest?> CheckWatchingAsync(Guid userId, Guid serieId, CancellationToken cancellationToken)
    {
        var providerName = catalog.GetProviderName(MediaType.Serie);
        var externalIds = await context.ExternalIds
            .AsNoTracking()
            .Where(e => e.MediaId == serieId && e.ProviderName == providerName)
            .Select(e => e.Value)
            .ToListAsync(cancellationToken);
        if (externalIds.Count == 0)
            return null;

        var follow = await context.SerieFollows
            .AsNoTracking()
            .FirstOrDefaultAsync(
                f => f.Kind == SerieFollowKind.Watching
                    && f.IsActive
                    && f.ProviderName == providerName
                    && externalIds.Contains(f.ExternalId),
                cancellationToken);
        if (follow is null)
            return null;

        // The last season the server has, and what this account has left to watch of it.
        var episodes = await context.Medias
            .OfType<SerieEpisode>()
            .AsNoTracking()
            .Where(e => e.SerieId == serieId && (e.IndexedFiles.Any() || e.RemoteIndexedFiles.Any()))
            .Select(e => new { e.Id, e.Season.SeasonNumber })
            .ToListAsync(cancellationToken);
        var lastSeason = episodes.Where(e => e.SeasonNumber >= SerieSeasonRules.MinSeason).Select(e => e.SeasonNumber).DefaultIfEmpty().Max();
        if (lastSeason < SerieSeasonRules.MinSeason)
            return null;

        var lastEpisodes = episodes.Where(e => e.SeasonNumber == lastSeason).Select(e => e.Id).ToList();
        var watched = await context.UserMediaStates
            .AsNoTracking()
            .CountAsync(s => s.UserId == userId && s.IsCompleted && lastEpisodes.Contains(s.MediaId), cancellationToken);
        if (lastEpisodes.Count - watched > WatchingThreshold)
            return null;

        if (!await MayAskAsync(follow.UserId, [], cancellationToken))
            return null;

        var next = lastSeason + 1;
        var created = await AskAsync(follow, details => details.Seasons?.Any(s => s.Number == next) == true ? [next] : [], cancellationToken);
        return created;
    }

    private async Task<int> CheckUpcomingAsync(SerieFollow follow, CancellationToken cancellationToken)
    {
        var since = DateOnly.FromDateTime((follow.ActivatedAt ?? follow.Created).UtcDateTime);
        var request = await AskAsync(
            follow,
            details => (details.Seasons ?? [])
                .Where(s => s.Number >= SerieSeasonRules.MinSeason && s.AirDate is { } date && date >= since)
                .Select(s => s.Number)
                .ToList(),
            cancellationToken);
        return request?.SeasonNumbers.Count ?? 0;
    }

    // Asks, in the name of the author of the follow, for the seasons the choice names that the
    // server has not, nobody asks for and no administrator refused.
    private async Task<MediaRequest?> AskAsync(
        SerieFollow follow,
        Func<ExternalTitleDetails, IReadOnlyList<int>> choose,
        CancellationToken cancellationToken)
    {
        var details = await catalog.GetDetailsAsync(MediaType.Serie, follow.ExternalId, cancellationToken);
        if (details is null)
            return null;

        var wanted = choose(details);
        if (wanted.Count == 0)
            return null;

        MediaRequest request;
        using (await gate.EnterAsync(cancellationToken))
        {
            var states = await seasons.GetSeasonsAsync(follow.ProviderName, details, cancellationToken);
            var declined = await seasons.ReadDeclinedSeasonsAsync(follow.ProviderName, follow.ExternalId, cancellationToken);
            var asked = states
                .Where(s => s.CanRequest && wanted.Contains(s.Number) && !declined.Contains(s.Number))
                .Select(s => s.Number)
                .ToList();
            if (asked.Count == 0)
                return null;

            var now = timeProvider.GetUtcNow();
            request = new MediaRequest
            {
                Id = Guid.NewGuid(),
                UserId = follow.UserId,
                MediaType = MediaType.Serie,
                ProviderName = follow.ProviderName,
                ExternalId = follow.ExternalId,
                Title = MediaRequestProcessor.FitTitle(details.Title.Title),
                ReleaseYear = details.Title.ReleaseYear,
                PosterUrl = MediaRequestProcessor.FitPosterUrl(details.Title.PosterUrl),
                Seasons = MediaRequest.FormatSeasons(asked),
                FromFollow = true,
                Status = MediaRequestStatus.Approved,
                RequestedAt = now,
                DecidedAt = now
            };
            await ApplyDestinationAsync(request, follow, cancellationToken);
            MediaRequestPoster.Attach(request);
            context.MediaRequests.Add(request);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // What could not be saved is let go, or it would fail the next save too.
                MediaRequestPoster.Detach(context, request);
                context.MediaRequests.Remove(request);
                throw;
            }
        }

        // Saved: the service that fetches series hears about it next.
        submissions.Notify();
        await processor.NotifyAsync(request, cancellationToken);
        await events.PublishAsync(request, cancellationToken);
        logger.LogInformation(
            "Follow {FollowId} of series {ExternalId} asked for seasons {Seasons}", follow.Id, follow.ExternalId, request.Seasons);
        return request;
    }

    // The seasons go to the library of the follow, else to the one of the request it was
    // started with (with its profile), else to the default one.
    private async Task ApplyDestinationAsync(MediaRequest request, SerieFollow follow, CancellationToken cancellationToken)
    {
        var origin = follow.RequestId is { } requestId
            ? await context.MediaRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken)
            : null;
        var libraryId = follow.DestinationLibraryId ?? origin?.DestinationLibraryId;
        var destination = libraryId is null
            ? null
            : await context.LibraryRequestDestinations.AsNoTracking().FirstOrDefaultAsync(d => d.LibraryId == libraryId, cancellationToken);
        if (destination is not null && origin is not null && origin.DestinationLibraryId == destination.LibraryId)
        {
            RequestDestinationService.Inherit(request, origin);
            return;
        }

        await destinations.ApplyAsync(request, destination, cancellationToken: cancellationToken);
    }

    // A follow asks nothing while series requests are off or its author may no longer ask.
    private async Task<bool> MayAskAsync(Guid userId, Dictionary<Guid, bool> known, CancellationToken cancellationToken)
    {
        if (known.TryGetValue(userId, out var allowed))
            return allowed;

        allowed = (await accessService.GetForAsync(userId, cancellationToken)).CanRequest(MediaType.Serie);
        known[userId] = allowed;
        return allowed;
    }
}
