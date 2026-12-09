using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Hands over the accepted requests no service heard about yet: the albums an artist request
/// or a follow brought, the seasons a followed series asked for, a title whose hand-over was cut short, and what was accepted before
/// a service was set up for its kind of title. Each request is saved as soon as its service
/// answered, so stopping in the middle loses nothing.
/// </summary>
public sealed class MediaRequestSubmitter(
    IApplicationDbContext context,
    MediaRequestProcessor processor,
    MediaRequestEventPublisher events,
    TimeProvider timeProvider,
    ILogger<MediaRequestSubmitter> logger)
{
    /// <summary>
    /// How long a title accepted on its own is left to whoever accepted it, who hands it over
    /// in the same call. Past that, the hand-over was cut short and is done here.
    /// </summary>
    public static readonly TimeSpan HandOverGrace = TimeSpan.FromMinutes(5);

    /// <summary>Returns the number of requests a service was told about.</summary>
    public async Task<int> SubmitWaitingAsync(CancellationToken cancellationToken = default)
    {
        var limit = timeProvider.GetUtcNow() - HandOverGrace;
        var waiting = (await context.MediaRequests
                .Where(r => r.Status == MediaRequestStatus.Approved
                    && r.MediaType != MediaType.MusicArtist
                    && r.FulfillerReference == null)
                .ToListAsync(cancellationToken))
            .Where(r => r.ParentRequestId is not null || r.FromFollow || r.DecidedAt is null || r.DecidedAt < limit)
            .OrderBy(r => r.RequestedAt)
            .ToList();

        var submitted = 0;
        foreach (var request in waiting)
        {
            try
            {
                if (!await processor.SubmitAsync(request, cancellationToken))
                    continue;

                await context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Request {RequestId} could not be handed over", request.Id);
                continue;
            }

            submitted++;
            if (request.Status == MediaRequestStatus.Failed)
            {
                await processor.NotifyAsync(request, cancellationToken);
                await events.PublishAsync(request, cancellationToken);
            }
        }

        if (submitted > 0)
            logger.LogInformation("{Count} accepted requests were handed over", submitted);

        return submitted;
    }
}
