using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// Reads the lists of music the Discover page shows to everybody, a moment after the server
/// started and then every hour, so that nobody opens the page on sources that take seconds
/// to answer. A list that is still fresh costs nothing: it is read again only once old.
/// </summary>
public class MusicDiscoveryWarmupService(
    IServiceScopeFactory scopeFactory,
    ILogger<MusicDiscoveryWarmupService> logger) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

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
                delay = Interval;

                await using var scope = scopeFactory.CreateAsyncScope();
                var settings = await scope.ServiceProvider.GetRequiredService<IDiscoverySettingsService>().GetAsync(stoppingToken);
                if (settings.Discovers(MediaType.MusicAlbum))
                    await scope.ServiceProvider.GetRequiredService<ExternalMusicCatalogService>().WarmAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while reading the lists of music ahead");
            }
        }
    }
}
