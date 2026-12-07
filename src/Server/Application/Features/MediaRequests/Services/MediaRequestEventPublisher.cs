using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Tells the notification rules what happens to the media requests and to the watchlists.
/// A rule that cannot be delivered must never fail the request it is about: nothing thrown
/// here reaches the caller, except a cancellation.
/// </summary>
public sealed class MediaRequestEventPublisher(
    IApplicationDbContext context,
    IDomainEventPublisher publisher,
    TimeProvider timeProvider,
    ILogger<MediaRequestEventPublisher> logger)
{
    // Several titles can reach the catalog at once: what was announced is read and written
    // by one check at a time, so a title is never announced twice.
    private static readonly SemaphoreSlim _watchlistGate = new(1, 1);

    /// <summary>
    /// Publishes the event that matches the status the request has now. Call it after the save.
    /// The albums an artist request brought at once say nothing: the request for the artist
    /// speaks for them. An album a follow asked for later speaks for itself.
    /// </summary>
    public async Task PublishAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        if (request is { ParentRequestId: not null, FromFollow: false })
            return;

        try
        {
            var userName = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == request.UserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);

            await publisher.PublishAsync(Create(request, userName), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about media request {RequestId}", request.Id);
        }
    }

    /// <summary>
    /// Publishes one event per watchlist entry whose title reached the catalog and that was
    /// not announced yet. Returns the number of entries announced.
    /// </summary>
    public Task<int> AnnounceWatchlistArrivalsAsync(CancellationToken cancellationToken = default) =>
        CheckWatchlistsAsync(AnnounceWatchlistArrivalsCoreAsync, cancellationToken);

    /// <summary>
    /// Same, for the watchlist entries about <paramref name="media"/> only: what a metadata
    /// refresh asks, so a scan of many titles does not read every watchlist each time.
    /// </summary>
    public Task<int> AnnounceWatchlistArrivalsAsync(BaseMedia media, CancellationToken cancellationToken = default)
    {
        if (media is not (Movie or Serie or MusicAlbum or MusicArtist))
            return Task.FromResult(0);

        var mediaType = media switch
        {
            Serie => MediaType.Serie,
            MusicAlbum => MediaType.MusicAlbum,
            MusicArtist => MediaType.MusicArtist,
            _ => MediaType.Movie
        };
        var ids = media.ExternalIds.Select(e => (e.ProviderName, e.Value)).ToHashSet();
        return ids.Count == 0
            ? Task.FromResult(0)
            : CheckWatchlistsAsync(ct => AnnounceWatchlistArrivalsOfAsync(mediaType, ids, ct), cancellationToken);
    }

    private async Task<int> CheckWatchlistsAsync(Func<CancellationToken, Task<int>> check, CancellationToken cancellationToken)
    {
        try
        {
            await _watchlistGate.WaitAsync(cancellationToken);
            try
            {
                return await check(cancellationToken);
            }
            finally
            {
                _watchlistGate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about the watchlist titles that arrived");
            return 0;
        }
    }

    public static MediaRequestEvent Create(MediaRequest request, string? userName) => request.Status switch
    {
        MediaRequestStatus.Approved => new MediaRequestApprovedEvent(request, userName),
        MediaRequestStatus.Declined => new MediaRequestDeclinedEvent(request, userName),
        MediaRequestStatus.Failed => new MediaRequestFailedEvent(request, userName),
        MediaRequestStatus.Available => new MediaRequestAvailableEvent(request, userName),
        _ => new MediaRequestPendingEvent(request, userName)
    };

    private async Task<int> AnnounceWatchlistArrivalsCoreAsync(CancellationToken cancellationToken)
    {
        var items = await context.WatchlistItems
            .Include(i => i.User)
            .Where(i => i.AnnouncedAt == null)
            .ToListAsync(cancellationToken);

        return await AnnounceAsync(items, cancellationToken);
    }

    private async Task<int> AnnounceWatchlistArrivalsOfAsync(
        MediaType mediaType, HashSet<(string ProviderName, string Value)> ids, CancellationToken cancellationToken)
    {
        var values = ids.Select(i => i.Value).Distinct().ToList();
        var items = (await context.WatchlistItems
                .Include(i => i.User)
                .Where(i => i.AnnouncedAt == null && i.MediaType == mediaType && values.Contains(i.ExternalId))
                .ToListAsync(cancellationToken))
            .Where(i => ids.Contains((i.ProviderName, i.ExternalId)))
            .ToList();

        return await AnnounceAsync(items, cancellationToken);
    }

    // The entry remembers it was announced, and is saved before the rules hear about it: a
    // rule that fails, or a check that runs again, never tells the same arrival twice.
    private async Task<int> AnnounceAsync(List<WatchlistItem> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return 0;

        var arrived = new List<WatchlistItem>();
        foreach (var group in items.GroupBy(i => i.ProviderName))
        {
            var values = group.Select(i => i.ExternalId).Distinct().ToList();
            var inCatalog = await MediaRequestAvailabilityService.FindInCatalogAsync(context, group.Key, values, cancellationToken);
            arrived.AddRange(group.Where(i => inCatalog.Contains((i.MediaType, i.ExternalId))));
        }

        if (arrived.Count == 0)
            return 0;

        var now = timeProvider.GetUtcNow();
        foreach (var item in arrived)
            item.AnnouncedAt = now;
        await context.SaveChangesAsync(cancellationToken);

        foreach (var item in arrived)
            await PublishSafelyAsync(new WatchlistTitleAvailableEvent(item, item.User?.DisplayName), cancellationToken);

        return arrived.Count;
    }

    private async Task PublishSafelyAsync(BaseEvent domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await publisher.PublishAsync(domainEvent, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about {EventType}", domainEvent.GetType().Name);
        }
    }
}
