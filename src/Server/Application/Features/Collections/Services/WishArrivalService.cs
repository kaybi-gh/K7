using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Collections.Services;

/// <summary>
/// When a wished title reaches the catalog, its entry stays where it is and becomes the media,
/// and the notification rules hear about it once per account. A failure here must never fail
/// what found the title: nothing thrown reaches the caller, except a cancellation.
/// </summary>
public sealed class WishArrivalService(
    IApplicationDbContext context,
    IDomainEventPublisher publisher,
    TimeProvider timeProvider,
    ILogger<WishArrivalService> logger)
{
    // Several titles can reach the catalog at once: entries are read and written by one check
    // at a time, so a title is never announced twice.
    private static readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Checks every wished title the server did not have. Returns the number of entries that
    /// became a media of the catalog.
    /// </summary>
    public Task<int> CheckAsync(CancellationToken cancellationToken = default) =>
        GuardAsync(ct => ResolveAsync(PendingEntries(), ct), cancellationToken);

    /// <summary>
    /// Same, for the entries about <paramref name="media"/> only: what a metadata refresh asks,
    /// so a scan of many titles does not read every wish collection each time.
    /// </summary>
    public Task<int> CheckAsync(BaseMedia media, CancellationToken cancellationToken = default)
    {
        MediaType? mediaType = media switch
        {
            Movie => MediaType.Movie,
            Serie => MediaType.Serie,
            MusicAlbum => MediaType.MusicAlbum,
            MusicArtist => MediaType.MusicArtist,
            _ => null
        };
        var values = media.ExternalIds.Select(e => e.Value).Distinct().ToList();
        if (mediaType is null || values.Count == 0)
            return Task.FromResult(0);

        return GuardAsync(
            ct => ResolveAsync(PendingEntries().Where(i => i.ExternalMediaType == mediaType && values.Contains(i.ExternalId!)), ct),
            cancellationToken);
    }

    private IQueryable<CollectionItem> PendingEntries() =>
        context.CollectionItems
            .Include(i => i.Collection)
                .ThenInclude(c => c.User)
            .Where(i => i.MediaId == null && i.ExternalId != null && i.ProviderName != null && i.ExternalMediaType != null);

    private async Task<int> GuardAsync(Func<CancellationToken, Task<int>> check, CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                return await check(cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The wished titles that reached the catalog could not be checked");
            return 0;
        }
    }

    // The entry is saved as the media, and as announced, before the rules hear about it: a rule
    // that fails, or a check that runs again, never tells the same arrival twice.
    private async Task<int> ResolveAsync(IQueryable<CollectionItem> query, CancellationToken cancellationToken)
    {
        var items = await query.ToListAsync(cancellationToken);
        if (items.Count == 0)
            return 0;

        var arrived = new List<(CollectionItem Item, Guid MediaId)>();
        foreach (var group in items.GroupBy(i => i.ProviderName!))
        {
            var values = group.Select(i => i.ExternalId!).Distinct().ToList();
            var matches = (await ExternalCatalogMatcher.FindAsync(context, group.Key, values, cancellationToken))
                .GroupBy(m => (m.MediaType, m.Value))
                .ToDictionary(g => g.Key, g => g.First().MediaId);

            foreach (var item in group)
            {
                if (matches.TryGetValue((item.ExternalMediaType!.Value, item.ExternalId!), out var mediaId))
                    arrived.Add((item, mediaId));
            }
        }

        if (arrived.Count == 0)
            return 0;

        // A collection that already holds the media keeps that entry: the title is not shown twice.
        var collectionIds = arrived.Select(a => a.Item.CollectionId).Distinct().ToList();
        var mediaIds = arrived.Select(a => a.MediaId).Distinct().ToList();
        var taken = (await context.CollectionItems
                .AsNoTracking()
                .Where(i => collectionIds.Contains(i.CollectionId) && i.MediaId != null && mediaIds.Contains(i.MediaId.Value))
                .Select(i => new { i.CollectionId, MediaId = i.MediaId!.Value })
                .ToListAsync(cancellationToken))
            .Select(i => (i.CollectionId, i.MediaId))
            .ToHashSet();

        var now = timeProvider.GetUtcNow();
        var toAnnounce = new List<CollectionItem>();
        foreach (var (item, mediaId) in arrived)
        {
            if (item.AnnouncedAt is null)
                toAnnounce.Add(item);

            item.AnnouncedAt ??= now;
            if (!taken.Add((item.CollectionId, mediaId)))
                context.CollectionItems.Remove(item);
            else
                item.MediaId = mediaId;
        }

        await context.SaveChangesAsync(cancellationToken);

        // One event per account and title, even when it is wished in several collections.
        var events = toAnnounce
            .GroupBy(i => (i.Collection.UserId, i.ProviderName, i.ExternalMediaType, i.ExternalId))
            .Select(g => g.First());
        foreach (var item in events)
            await PublishSafelyAsync(new WatchlistTitleAvailableEvent(item, item.Collection.User?.DisplayName), cancellationToken);

        return arrived.Count;
    }

    private async Task PublishSafelyAsync(WatchlistTitleAvailableEvent domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await publisher.PublishAsync(domainEvent, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The notification rules could not be told about wished title {ExternalId}", domainEvent.ExternalId);
        }
    }
}
