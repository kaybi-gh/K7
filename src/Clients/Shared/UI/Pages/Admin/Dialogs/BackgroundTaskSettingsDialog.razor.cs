using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

public partial class BackgroundTaskSettingsDialog : IDisposable
{
    private const int MaxLaneLimit = 32;
    private const int MaxWorkerCount = 32;
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(500);

    // What each lane works on, for the reader: the server only knows the lanes.
    private static readonly LaneGroup[] LaneGroups =
    [
        new("GroupFiles", [BackgroundTaskLane.LibraryScan, BackgroundTaskLane.Probe]),
        new("GroupPlayback", [BackgroundTaskLane.FfmpegPrepare, BackgroundTaskLane.MediaAnalysis, BackgroundTaskLane.DownloadTranscode]),
        new("GroupImages", [BackgroundTaskLane.ImageExtract, BackgroundTaskLane.ImageProcessing]),
        new("GroupOnline", [BackgroundTaskLane.Metadata, BackgroundTaskLane.Federation])
    ];

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Inject] private IBackgroundTaskService BackgroundTaskService { get; set; } = default!;
    [Inject] private K7.Clients.Shared.Services.K7HubClient K7HubClient { get; set; } = default!;
    [Inject] private IStringLocalizer<AdminBackgroundTasksPanel> EnumL { get; set; } = default!;

    private BackgroundTaskSettingsDto? _settings;
    private bool _isLoading = true;
    private bool _isPaused;
    private int _workerCount;
    private Dictionary<BackgroundTaskLane, int> _laneLimits = new();
    private readonly CancellationTokenSource _cts = new();
    private Timer? _debounceTimer;

    protected override async Task OnInitializedAsync()
    {
        K7HubClient.BackgroundTaskUpdated += OnBackgroundTaskUpdated;
        await LoadSettingsAsync(initial: true);
        _isLoading = false;
    }

    public void Dispose()
    {
        K7HubClient.BackgroundTaskUpdated -= OnBackgroundTaskUpdated;
        _debounceTimer?.Dispose();
        _cts.Cancel();
        _cts.Dispose();
    }

    private void OnBackgroundTaskUpdated()
    {
        _debounceTimer?.Dispose();
        _debounceTimer = new Timer(_ =>
        {
            _ = InvokeAsync(async () =>
            {
                await LoadSettingsAsync();
                StateHasChanged();
            });
        }, null, DebounceDelay, Timeout.InfiniteTimeSpan);
    }

    private async Task LoadSettingsAsync(bool initial = false)
    {
        try
        {
            _settings = await BackgroundTaskService.GetSettingsAsync(_cts.Token);
            if (initial)
            {
                _workerCount = Math.Clamp(_settings.WorkerCount, 1, MaxWorkerCount);
                _isPaused = _settings.IsPaused;
                _laneLimits = _settings.Lanes.ToDictionary(l => l.Lane, l => l.Limit);
            }
        }
        catch (OperationCanceledException)
        {
            // Dialog closed
        }
        catch
        {
            if (initial)
            {
                _settings = null;
            }
        }
    }

    private string GetLaneLabel(BackgroundTaskLane lane) =>
        BackgroundTaskLabelHelper.GetLaneLabel(EnumL, lane);

    private int GetLaneLimit(BackgroundTaskLane lane) => _laneLimits.GetValueOrDefault(lane);

    private void SetLaneLimit(BackgroundTaskLane lane, int value) =>
        _laneLimits[lane] = Math.Clamp(value, 0, MaxLaneLimit);

    /// <summary>What replaces the description of a lane while there is something to say.</summary>
    private string? GetLaneState(BackgroundTaskLane lane)
    {
        if (_isPaused)
        {
            return null;
        }

        var stats = _settings?.Lanes.FirstOrDefault(l => l.Lane == lane);
        var (active, pending) = (stats?.ActiveCount ?? 0, stats?.PendingCount ?? 0);
        if (GetLaneLimit(lane) == 0)
        {
            return pending > 0 ? string.Format(L["LanePausedPending"], pending) : L["LanePaused"];
        }

        return active + pending > 0 ? string.Format(L["LaneActivity"], active, pending) : null;
    }

    private void Cancel() => Dialog.Cancel();

    private void Submit()
    {
        var request = new UpdateBackgroundTaskSettingsRequest
        {
            IsPaused = _isPaused,
            WorkerCount = Math.Clamp(_workerCount, 1, MaxWorkerCount),
            LaneLimits = _laneLimits
        };
        Dialog.Close(K7DialogResult.Ok(request));
    }

    private sealed record LaneGroup(string TitleKey, BackgroundTaskLane[] Lanes);
}
