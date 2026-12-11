using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

/// <summary>
/// Reads the lists of music the Discover page shows to everybody, a moment after the server
/// started and then every hour, so that nobody opens the page on sources that take seconds
/// to answer. A list that is still fresh costs nothing: it is read again only once old.
/// Nothing is read while nobody sees music in Discover: the server does not suggest it and no
/// account was given it.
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
                var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
                if (await SomebodySeesMusicAsync(context, settings, stoppingToken))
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

    /// <summary>
    /// Music shows in Discover for somebody: the server suggests it, or its page is on and an
    /// account was given music among its own kinds. The policy of an account is JSON kept as
    /// text, where the value of the kind only stands for a kind of Discover it sees.
    /// </summary>
    public static async Task<bool> SomebodySeesMusicAsync(
        IApplicationDbContext context, DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        if (!settings.DiscoverEnabled)
            return false;
        if (settings.Discovers(MediaType.MusicAlbum))
            return true;

        var key = UserSettingKeys.MediaRequestPolicy.Name;
        return await context.UserSettings
            .AsNoTracking()
            .AnyAsync(s => s.Key == key && s.Value.Contains(MediaRequestRights.MusicDiscover), cancellationToken);
    }
}
