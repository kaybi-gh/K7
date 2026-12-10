using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Reads how far the service that fetches a title is. The pages that show it ask again every
/// few seconds while they are open, so an answer is kept a short time and shared: by title at
/// the service here, and the queue of the service for all its titles in <see cref="MediaServiceSnapshotCache"/>.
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

        // Several requests may name the same series at the service, each for its own seasons:
        // what the service says is kept once, and narrowed to each request after.
        var cacheKey = $"media-request-progress|{request.FulfillerName}|{request.FulfillerReference}";
        FulfillmentProgress? read;
        if (cache.TryGetValue(cacheKey, out var cached) && cached is ProgressEntry entry)
            read = entry.Progress;
        else
        {
            read = await ReadAsync(request, cancellationToken);
            cache.SetWithSize(cacheKey, new ProgressEntry(read), _cacheDuration);
        }

        return read is null ? null : ToDto(Narrow(read, request));
    }

    private async Task<FulfillmentProgress?> ReadAsync(MediaRequest request, CancellationToken cancellationToken)
    {
        var fulfiller = await fulfillers.FindByNameAsync(request.FulfillerName!, cancellationToken);
        if (fulfiller is null)
            return null;

        try
        {
            return await fulfiller.GetProgressAsync(request.FulfillerReference!, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Progress of request {RequestId} could not be read at {Fulfiller}", request.Id, fulfiller.Name);
            return null;
        }
    }

    /// <summary>
    /// A request for some seasons follows those seasons only: the series may have others
    /// downloading or missing that the request did not ask for.
    /// </summary>
    public static FulfillmentProgress Narrow(FulfillmentProgress progress, MediaRequest request)
    {
        if (request.MediaType != MediaType.Serie || progress.Seasons is not { Count: > 0 } seasons)
            return progress;

        var asked = request.SeasonNumbers;
        if (asked.Count == 0)
            return progress;

        var mine = seasons.Where(season => asked.Contains(season.SeasonNumber)).ToList();
        return mine.Count == 0 ? progress with { Seasons = [] } : MediaRequestProgressRules.Combine(mine);
    }

    private static MediaRequestProgressDto ToDto(FulfillmentProgress progress) =>
        new()
        {
            State = progress.State,
            Percent = Clamp(progress.Percent),
            EstimatedCompletion = progress.EstimatedCompletion,
            Seasons = (progress.Seasons ?? [])
                .Select(season => new MediaRequestSeasonProgressDto
                {
                    SeasonNumber = season.SeasonNumber,
                    EpisodeCount = season.EpisodeCount,
                    EpisodeFileCount = season.EpisodeFileCount,
                    DownloadingCount = season.DownloadingCount,
                    State = season.State,
                    Percent = Clamp(season.Percent),
                    EstimatedCompletion = season.EstimatedCompletion
                })
                .ToList()
        };

    private static double? Clamp(double? percent) => percent is { } value ? Math.Clamp(value, 0, 100) : null;

    private sealed record ProgressEntry(FulfillmentProgress? Progress);
}
