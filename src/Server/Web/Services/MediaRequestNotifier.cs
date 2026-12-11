using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Server.Web.Endpoints.Hubs;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace K7.Server.Web.Services;

internal sealed class MediaRequestNotifier(
    IHubContext<K7Hub, IK7HubClient> hubContext,
    ILogger<MediaRequestNotifier> logger) : IMediaRequestNotifier
{
    public async Task NotifyMediaRequestUpdatedAsync(
        string identityUserId,
        MediaType mediaType,
        string externalId,
        MediaRequestStatus status,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Sending media request update to group '{IdentityUserId}' for {MediaType} {ExternalId} (status={Status})",
            identityUserId, mediaType, externalId, status);
        await hubContext.Clients.Group(identityUserId).ReceiveMediaRequestUpdated(mediaType, externalId, status);
    }

    public async Task NotifyMediaIssueUpdatedAsync(
        string identityUserId,
        Guid issueId,
        MediaIssueStatus status,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Sending media issue update to group '{IdentityUserId}' for {IssueId} (status={Status})",
            identityUserId, issueId, status);
        await hubContext.Clients.Group(identityUserId).ReceiveMediaIssueUpdated(issueId, status);
    }

    public async Task NotifyAdminRequestQueueChangedAsync(CancellationToken cancellationToken = default) =>
        await hubContext.Clients.Group(K7Hub.AdminStreamsGroup).ReceiveAdminRequestQueueChanged();
}
