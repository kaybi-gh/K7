using K7.Server.Application.Features.Medias.Commands.NormalizeMediaSortTitles;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// A moment after the server started, normalizes the sort titles stored before they were
/// normalized on write (see <see cref="NormalizeMediaSortTitlesCommand"/>). Reads every sort
/// title once per start and writes only the ones that change, so it is idle once they are fixed.
/// </summary>
public sealed class MediaSortTitleRepairService(
    IServiceScopeFactory scopeFactory,
    ILogger<MediaSortTitleRepairService> logger) : BackgroundService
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
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new NormalizeMediaSortTitlesCommand(), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error while normalizing media sort titles");
        }
    }
}
