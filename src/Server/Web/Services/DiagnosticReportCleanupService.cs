using K7.Server.Application.Features.DiagnosticReports;

namespace K7.Server.Web.Services;

internal sealed class DiagnosticReportCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<DiagnosticReportCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CleanupInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var reports = scope.ServiceProvider.GetRequiredService<DiagnosticReportService>();
                await reports.EnforceQuotasAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error cleaning up diagnostic reports");
            }
        }
    }
}
