using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>Looks once a day for what the followed artists released.</summary>
public class ArtistFollowSchedulerService(
    IServiceScopeFactory scopeFactory,
    ILogger<ArtistFollowSchedulerService> logger) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SetupCompletionGate.WaitUntilCompletedAsync(scopeFactory, logger, stoppingToken);
        if (stoppingToken.IsCancellationRequested)
            return;

        var delay = StartDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, stoppingToken);
                delay = CheckInterval;

                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ArtistFollowService>().CheckAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in artist follow scheduler");
            }
        }
    }
}
