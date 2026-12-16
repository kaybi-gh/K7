using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MusicIntelligence.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace K7.Server.Infrastructure.ExternalServices;

/// <summary>
/// Starts AudioMuse analyses so new music does not stay unknown to it.
/// After music files reach an album, it waits until no file has arrived for the configured delay,
/// then asks AudioMuse to analyse the albums with file activity since the last analysis (the head
/// of the OpenSubsonic "newest" list). It can also analyse the whole library every few days.
/// AudioMuse skips the tracks it already knows, so a larger scope only costs listing time.
/// </summary>
public sealed class MusicIntelligenceAnalysisScheduler(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<MusicIntelligenceAnalysisScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    /// <summary>Files indexed this recently and still without an album hold the analysis back.</summary>
    private static readonly TimeSpan WaitingFileWindow = TimeSpan.FromHours(1);

    private readonly object _gate = new();
    private DateTimeOffset? _requestedAt;
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;

    public void RequestAnalysis()
    {
        lock (_gate)
        {
            _requestedAt = timeProvider.GetUtcNow();
        }
    }

    /// <summary>One scheduling pass. Public for tests; the hosted loop calls it every minute.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        DateTimeOffset? requestedAt;
        lock (_gate)
        {
            if (now < _notBefore)
                return;

            requestedAt = _requestedAt;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var adapter = scope.ServiceProvider.GetRequiredService<AudioMuseMusicIntelligenceAdapter>();
        var settings = await adapter.GetSettingsAsync(cancellationToken);
        if (settings is not { Enabled: true } || string.IsNullOrWhiteSpace(settings.BaseUrl))
            return;

        var settingsService = scope.ServiceProvider.GetRequiredService<IServerSettingsService>();

        if (settings.FullAnalysisIntervalDays > 0)
        {
            var interval = TimeSpan.FromDays(Math.Min(settings.FullAnalysisIntervalDays, MusicIntelligenceSettingsDto.MaxFullAnalysisIntervalDays));
            var lastFull = await settingsService.GetAsync(ServerSettingKeys.AudioMuseLastFullAnalysis, cancellationToken);
            if (lastFull is null)
            {
                // The schedule starts when it is turned on, not with an analysis right away.
                await settingsService.SetAsync(ServerSettingKeys.AudioMuseLastFullAnalysis, now, cancellationToken);
            }
            else if (now - lastFull.Value >= interval)
            {
                logger.LogInformation("Starting the periodic AudioMuse analysis of the whole library");
                await StartAsync(adapter, settingsService, numRecentAlbums: 0, now, cancellationToken);
                return;
            }
        }

        if (!settings.AutoAnalysisEnabled || requestedAt is null)
            return;

        var delay = TimeSpan.FromMinutes(Math.Clamp(
            settings.AutoAnalysisDelayMinutes,
            1,
            MusicIntelligenceSettingsDto.MaxAutoAnalysisDelayMinutes));
        if (now - requestedAt.Value < delay)
            return;

        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (await MusicIntelligenceAnalysisScope.HasFilesWaitingForAlbumAsync(context, now - WaitingFileWindow, cancellationToken))
        {
            logger.LogDebug("AudioMuse analysis waits for music files that have no album yet");
            return;
        }

        var lastAnalysis = await settingsService.GetAsync(ServerSettingKeys.AudioMuseLastAnalysis, cancellationToken);
        var numRecentAlbums = 0;
        if (lastAnalysis is not null)
        {
            numRecentAlbums = await MusicIntelligenceAnalysisScope.CountRecentAlbumsAsync(context, lastAnalysis.Value, cancellationToken);
            if (numRecentAlbums == 0)
            {
                ClearRequest(now);
                return;
            }
        }

        // Without a previous analysis from K7 the albums AudioMuse misses are unknown: all of them (0).
        logger.LogInformation(
            "Starting an AudioMuse analysis of {NumRecentAlbums} album(s) with new or changed files (0 = all)",
            numRecentAlbums);
        await StartAsync(adapter, settingsService, numRecentAlbums, now, cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await SetupCompletionGate.WaitUntilCompletedAsync(scopeFactory, logger, stoppingToken);

            // Files may have arrived while K7 was stopped: check once the delay has passed.
            RequestAnalysis();

            using var timer = new PeriodicTimer(TickInterval, timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "AudioMuse analysis scheduling failed, retrying later");
                    Postpone(timeProvider.GetUtcNow());
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task StartAsync(
        AudioMuseMusicIntelligenceAdapter adapter,
        IServerSettingsService settingsService,
        int numRecentAlbums,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await adapter.HasActiveTaskAsync(cancellationToken))
        {
            logger.LogInformation("AudioMuse is busy with another task, analysis postponed");
            Postpone(now);
            return;
        }

        if (!await adapter.StartAnalysisAsync(numRecentAlbums, cancellationToken))
        {
            Postpone(now);
            return;
        }

        await settingsService.SetAsync(ServerSettingKeys.AudioMuseLastAnalysis, now, cancellationToken);
        if (numRecentAlbums == 0)
            await settingsService.SetAsync(ServerSettingKeys.AudioMuseLastFullAnalysis, now, cancellationToken);

        ClearRequest(now);
    }

    private void Postpone(DateTimeOffset now)
    {
        lock (_gate)
        {
            _notBefore = now + RetryDelay;
        }
    }

    /// <summary>Drops the pending request unless files arrived after <paramref name="handledAt"/>.</summary>
    private void ClearRequest(DateTimeOffset handledAt)
    {
        lock (_gate)
        {
            if (_requestedAt <= handledAt)
                _requestedAt = null;
        }
    }
}
