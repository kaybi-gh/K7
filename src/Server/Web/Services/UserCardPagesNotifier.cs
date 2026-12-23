using K7.Server.Application.Common.Interfaces;
using K7.Server.Web.Endpoints.Hubs;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace K7.Server.Web.Services;

/// <summary>
/// Tells all connected clients of a user, via the K7 hub, that they arranged Explore or My space.
/// </summary>
internal sealed class UserCardPagesNotifier(
    IHubContext<K7Hub, IK7HubClient> hubContext,
    ILogger<UserCardPagesNotifier> logger) : IUserCardPagesNotifier
{
    public async Task NotifyCardPagesUpdatedAsync(string identityUserId, CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Sending card pages change to group '{IdentityUserId}'",
            identityUserId);

        await hubContext.Clients
            .Group(identityUserId)
            .ReceiveCardPagesUpdated();
    }
}
