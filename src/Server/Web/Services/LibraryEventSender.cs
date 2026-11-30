using K7.Server.Application.Common.Interfaces;
using K7.Server.Web.Endpoints.Hubs;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Web.Services;

internal sealed class LibraryEventSender(
    IHubContext<K7Hub, IK7HubClient> hubContext,
    IServiceScopeFactory scopes,
    ILogger<LibraryEventSender> logger)
{
    public async Task SendBatchAsync(IReadOnlyList<MediaBatchItem> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return;

        await using var scope = scopes.CreateAsyncScope();
        var audience = scope.ServiceProvider.GetRequiredService<ILibraryNotificationAudience>();
        var targets = items
            .Select(item => new LibraryNotificationTarget(item.MediaId, item.LibraryId))
            .ToList();
        var slices = await audience.PartitionAsync(targets, cancellationToken);

        foreach (var slice in slices)
        {
            var payload = slice.ItemIndexes.Select(index => items[index]).ToList();
            logger.LogDebug(
                "Sending media batch of {Count} items to {GroupCount} hub groups",
                payload.Count,
                slice.IdentityUserIds.Count);
            await hubContext.Clients.Groups(slice.IdentityUserIds).ReceiveMediaBatchAdded(payload);
        }
    }

    public Task SendToLibraryAsync(
        Guid libraryId,
        Func<IK7HubClient, Task> send,
        CancellationToken cancellationToken)
        => SendAsync(
            audience => audience.RecipientsForLibraryAsync(libraryId, cancellationToken),
            send);

    public Task SendToMediaAsync(
        Guid mediaId,
        Func<IK7HubClient, Task> send,
        CancellationToken cancellationToken)
        => SendAsync(
            audience => audience.RecipientsForMediaAsync(mediaId, cancellationToken),
            send);

    private async Task SendAsync(
        Func<ILibraryNotificationAudience, Task<IReadOnlyList<string>>> recipientsFor,
        Func<IK7HubClient, Task> send)
    {
        await using var scope = scopes.CreateAsyncScope();
        var audience = scope.ServiceProvider.GetRequiredService<ILibraryNotificationAudience>();
        var recipients = await recipientsFor(audience);
        if (recipients.Count == 0)
            return;

        logger.LogDebug("Sending library notification to {GroupCount} hub groups", recipients.Count);
        await send(hubContext.Clients.Groups(recipients));
    }
}
