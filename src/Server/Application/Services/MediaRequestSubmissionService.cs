using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// Hands the accepted requests over, as soon as some are accepted and every so often for the
/// ones a service refused to hear about the first time.
/// </summary>
public class MediaRequestSubmissionService(
    IServiceScopeFactory scopeFactory,
    MediaRequestSubmissionSignal signal,
    ILogger<MediaRequestSubmissionService> logger) : BackgroundService
{
    private static readonly TimeSpan _sweepInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SetupCompletionGate.WaitUntilCompletedAsync(scopeFactory, logger, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var scope = scopeFactory.CreateAsyncScope())
                    await scope.ServiceProvider.GetRequiredService<MediaRequestSubmitter>().SubmitWaitingAsync(stoppingToken);

                await signal.WaitAsync(_sweepInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while handing media requests over");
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
