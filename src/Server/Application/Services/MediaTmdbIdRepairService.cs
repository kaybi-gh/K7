using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.RepairMediaTmdbIds;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// A moment after the server started, looks for TMDb ids that are not TMDb numbers (earlier
/// versions stored IMDb ids there) and, when there are some, queues their repair as a metadata
/// task on the TMDb lane. Once per start: nothing is queued when every id is right.
/// </summary>
public sealed class MediaTmdbIdRepairService(
    IServiceScopeFactory scopeFactory,
    ILogger<MediaTmdbIdRepairService> logger) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SetupCompletionGate.WaitUntilCompletedAsync(scopeFactory, logger, stoppingToken);
        if (stoppingToken.IsCancellationRequested)
            return;

        try
        {
            await Task.Delay(StartDelay, stoppingToken);
            await QueueIfNeededAsync(scopeFactory, logger, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error while looking for TMDb ids to repair");
        }
    }

    /// <summary>Queues the repair when some id needs it. True when it was queued.</summary>
    public static async Task<bool> QueueIfNeededAsync(
        IServiceScopeFactory scopeFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (!await RepairMediaTmdbIdsCommandHandler.AnyToRepairAsync(context, cancellationToken))
            return false;

        logger.LogInformation("Some TMDb ids are not TMDb numbers: queueing their repair");
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CreateBackgroundTaskCommand
        {
            Request = new RepairMediaTmdbIdsCommand(),
            Lane = BackgroundTaskLane.Metadata,
            WorkClass = BackgroundTaskWorkClass.CriticalEnrich,
            MetadataProviderName = "tmdb",
            TriggeredBy = BackgroundTaskTriggeredBy.System,
            MaxAttempts = 1,
            TimeoutSeconds = 3600
        }, cancellationToken);
        return true;
    }
}
