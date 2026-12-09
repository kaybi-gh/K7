using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// Keeps <see cref="MediaServiceLibraryIndex"/> up to date: a little after the start, every
/// <see cref="RefreshInterval"/>, and soon after K7 hands a request over or the services change.
/// </summary>
public class MediaServiceLibrarySyncService(
    IServiceScopeFactory scopeFactory,
    MediaServiceLibraryIndex index,
    ILogger<MediaServiceLibrarySyncService> logger) : BackgroundService
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);

    private static readonly TimeSpan _startDelay = TimeSpan.FromSeconds(30);

    // A request handed over is often followed by others: they are read together.
    private static readonly TimeSpan _settleDelay = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SetupCompletionGate.WaitUntilCompletedAsync(scopeFactory, logger, stoppingToken);

        try
        {
            await Task.Delay(_startDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var scope = scopeFactory.CreateAsyncScope())
                    await scope.ServiceProvider.GetRequiredService<MediaServiceLibraryRefresher>().RefreshAsync(stoppingToken);

                await index.WaitForRefreshAsync(RefreshInterval, stoppingToken);
                await Task.Delay(_settleDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error while reading the libraries of the media services");
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
