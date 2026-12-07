using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Moves a request from one state to the next. Callers save: the processor only changes the
/// entity and talks to the service that fetches the title.
/// </summary>
public sealed class MediaRequestProcessor(
    IApplicationDbContext context,
    IMediaRequestFulfillerSource fulfillers,
    ExternalCatalogService catalog,
    IMediaRequestNotifier notifier,
    TimeProvider timeProvider,
    ILogger<MediaRequestProcessor> logger)
{
    private const int MaxReasonLength = 1000;

    /// <summary>
    /// Accepts the request and hands it to the service chosen for its kind of title. Without
    /// one the request stays approved, for an administrator to add the title.
    /// A service that refuses leaves the request failed, so it can be approved again.
    /// </summary>
    public async Task ApproveAsync(MediaRequest request, Guid decidedByUserId, CancellationToken cancellationToken = default)
    {
        request.Status = MediaRequestStatus.Approved;
        request.DecidedAt = timeProvider.GetUtcNow();
        request.DecidedByUserId = decidedByUserId;
        request.DeclineReason = null;
        request.FailureReason = null;

        var fulfiller = await fulfillers.FindForAsync(request.MediaType, cancellationToken);
        if (fulfiller is null)
            return;

        try
        {
            var details = await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken);
            var target = new FulfillmentTarget(
                request.MediaType,
                request.Title,
                request.ReleaseYear,
                TmdbId: string.Equals(request.ProviderName, "tmdb", StringComparison.OrdinalIgnoreCase) ? request.ExternalId : null,
                details?.TvdbId,
                details?.ImdbId);

            request.FulfillerReference = await fulfiller.SubmitAsync(target, cancellationToken);
            request.FulfillerName = fulfiller.Name;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Request {RequestId} was refused by {Fulfiller}", request.Id, fulfiller.Name);
            request.Status = MediaRequestStatus.Failed;
            request.FailureReason = Truncate(ex.Message);
        }
    }

    public void Decline(MediaRequest request, Guid decidedByUserId, string? reason)
    {
        request.Status = MediaRequestStatus.Declined;
        request.DecidedAt = timeProvider.GetUtcNow();
        request.DecidedByUserId = decidedByUserId;
        request.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim());
    }

    /// <summary>Tells the clients of the requester, when the account still signs in.</summary>
    public async Task NotifyAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var identityUserId = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == request.UserId)
            .Select(u => u.IdentityUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrEmpty(identityUserId))
            return;

        try
        {
            await notifier.NotifyMediaRequestUpdatedAsync(
                identityUserId, request.MediaType, request.ExternalId, request.Status, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Request {RequestId} update could not be pushed", request.Id);
        }
    }

    private static string Truncate(string value) =>
        value.Length <= MaxReasonLength ? value : value[..MaxReasonLength];
}
