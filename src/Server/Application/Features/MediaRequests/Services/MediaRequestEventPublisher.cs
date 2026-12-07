using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Domain.Settings;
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
    IServerSettingsService serverSettings,
    ILogger<MediaRequestEventPublisher> logger)
{
    // Several titles can reach the catalog at once: the list of what was announced is read
    // and written by one check at a time, so a title is never announced twice.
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
    /// Publishes one event per watchlist entry whose title reached the catalog since the last
    /// check. The first check only remembers what is there, so a server that already has
    /// watchlists announces nothing old. Returns the number of entries announced.
    /// </summary>
    public Task<int> AnnounceWatchlistArrivalsAsync(CancellationToken cancellationToken = default) =>
        CheckWatchlistsAsync(AnnounceWatchlistArrivalsCoreAsync, cancellationToken);

    /// <summary>
    /// Same, for the watchlist entries about <paramref name="media"/> only: what a metadata
    /// refresh asks, so a scan of many titles does not read every watchlist each time. It
    /// leaves the entries of other titles alone; the whole check tidies them.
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
            .AsNoTracking()
            .Include(i => i.User)
            .ToListAsync(cancellationToken);

        var announced = Read(await serverSettings.GetAsync(ServerSettingKeys.AnnouncedWatchlistItems, cancellationToken));
        if (items.Count == 0 && announced is { Count: 0 })
            return 0;

        var arrived = new List<WatchlistItem>();
        foreach (var group in items.GroupBy(i => i.ProviderName))
        {
            var values = group.Select(i => i.ExternalId).Distinct().ToList();
            var inCatalog = await MediaRequestAvailabilityService.FindInCatalogAsync(context, group.Key, values, cancellationToken);
            arrived.AddRange(group.Where(i => inCatalog.Contains((i.MediaType, i.ExternalId))));
        }

        // An entry that was removed from its watchlist is forgotten. One whose title left the
        // catalog is kept, so it is not announced again when the title comes back.
        var existing = items.Select(i => i.Id).ToHashSet();
        var remembered = (announced ?? []).Where(existing.Contains).ToHashSet();
        var fresh = announced is null ? [] : arrived.Where(i => !remembered.Contains(i.Id)).ToList();
        remembered.UnionWith(arrived.Select(i => i.Id));

        if (announced is null || !remembered.SetEquals(announced))
        {
            await serverSettings.SetAsync(
                ServerSettingKeys.AnnouncedWatchlistItems,
                JsonSerializer.Serialize(remembered.Order()),
                cancellationToken);
        }

        foreach (var item in fresh)
            await PublishSafelyAsync(new WatchlistTitleAvailableEvent(item, item.User?.DisplayName), cancellationToken);

        return fresh.Count;
    }

    private async Task<int> AnnounceWatchlistArrivalsOfAsync(
        MediaType mediaType, HashSet<(string ProviderName, string Value)> ids, CancellationToken cancellationToken)
    {
        var values = ids.Select(i => i.Value).Distinct().ToList();
        var items = (await context.WatchlistItems
                .AsNoTracking()
                .Include(i => i.User)
                .Where(i => i.MediaType == mediaType && values.Contains(i.ExternalId))
                .ToListAsync(cancellationToken))
            .Where(i => ids.Contains((i.ProviderName, i.ExternalId)))
            .ToList();
        if (items.Count == 0)
            return 0;

        // Nothing was ever recorded: the whole check does it, and stays silent.
        var announced = Read(await serverSettings.GetAsync(ServerSettingKeys.AnnouncedWatchlistItems, cancellationToken));
        if (announced is null)
            return await AnnounceWatchlistArrivalsCoreAsync(cancellationToken);

        var fresh = new List<WatchlistItem>();
        foreach (var group in items.Where(i => !announced.Contains(i.Id)).GroupBy(i => i.ProviderName))
        {
            var inCatalog = await MediaRequestAvailabilityService.FindInCatalogAsync(
                context, group.Key, group.Select(i => i.ExternalId).Distinct().ToList(), cancellationToken);
            fresh.AddRange(group.Where(i => inCatalog.Contains((i.MediaType, i.ExternalId))));
        }

        if (fresh.Count == 0)
            return 0;

        announced.UnionWith(fresh.Select(i => i.Id));
        await serverSettings.SetAsync(
            ServerSettingKeys.AnnouncedWatchlistItems,
            JsonSerializer.Serialize(announced.Order()),
            cancellationToken);

        foreach (var item in fresh)
            await PublishSafelyAsync(new WatchlistTitleAvailableEvent(item, item.User?.DisplayName), cancellationToken);

        return fresh.Count;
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

    private static HashSet<Guid>? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<HashSet<Guid>>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
