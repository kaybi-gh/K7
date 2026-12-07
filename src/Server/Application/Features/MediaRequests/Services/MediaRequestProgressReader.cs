using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Reads how far the service that fetches a title is. The page of a title asks again every few
/// seconds while it is open, so an answer is kept a short time.
/// </summary>
public sealed class MediaRequestProgressReader(
    IMediaRequestFulfillerSource fulfillers,
    IBoundedMemoryCache cache,
    ILogger<MediaRequestProgressReader> logger)
{
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromSeconds(10);

    public async Task<MediaRequestProgressDto?> GetAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Status != MediaRequestStatus.Approved
            || string.IsNullOrEmpty(request.FulfillerName)
            || string.IsNullOrEmpty(request.FulfillerReference))
            return null;

        var cacheKey = $"media-request-progress|{request.FulfillerName}|{request.FulfillerReference}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is ProgressEntry entry)
            return entry.Progress;

        var fulfiller = await fulfillers.FindByNameAsync(request.FulfillerName, cancellationToken);
        MediaRequestProgressDto? progress = null;
        if (fulfiller is not null)
        {
            try
            {
                var read = await fulfiller.GetProgressAsync(request.FulfillerReference, cancellationToken);
                if (read is not null)
                {
                    progress = new MediaRequestProgressDto
                    {
                        State = read.State,
                        Percent = read.Percent is { } percent ? Math.Clamp(percent, 0, 100) : null,
                        EstimatedCompletion = read.EstimatedCompletion
                    };
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Progress of request {RequestId} could not be read at {Fulfiller}", request.Id, fulfiller.Name);
            }
        }

        cache.SetWithSize(cacheKey, new ProgressEntry(progress), _cacheDuration);
        return progress;
    }

    private sealed record ProgressEntry(MediaRequestProgressDto? Progress);
}
