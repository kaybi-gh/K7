using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// Shows how far the download of a request is and reads it again every <see cref="RefreshInterval"/>
/// while the request is approved and handed to a service. The server keeps what the service
/// answered a few seconds and shares it between viewers, so the service is not asked once per
/// screen. Shows the progress the request came with until the first read answers.
/// </summary>
public partial class MediaRequestLiveProgress : IDisposable
{
    /// <summary>How often the progress is read again: the same pace as the page of a title.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    private readonly CancellationTokenSource _disposal = new();
    private Timer? _timer;
    private Guid? _requestId;
    private MediaRequestProgressDto? _progress;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;

    [Parameter, EditorRequired] public MediaRequestDto Request { get; set; } = default!;

    /// <summary>The time the remaining duration is counted from. The clock of the device when not set.</summary>
    [Parameter] public DateTimeOffset? Now { get; set; }

    /// <summary>How often to read again. <see cref="RefreshInterval"/> when not set.</summary>
    [Parameter] public TimeSpan? Interval { get; set; }

    private bool Follows => Request is { Status: MediaRequestStatus.Approved, Fulfiller: { Length: > 0 } };

    protected override async Task OnParametersSetAsync()
    {
        if (_requestId == Request.Id && (_timer is not null) == Follows)
            return;

        var changed = _requestId != Request.Id;
        _requestId = Request.Id;
        _timer?.Dispose();
        _timer = null;

        if (changed)
            _progress = Request.Progress;

        if (!Follows)
        {
            _progress = Request.Status == MediaRequestStatus.Approved ? Request.Progress : null;
            return;
        }

        var interval = Interval ?? RefreshInterval;
        _timer = new Timer(_ => InvokeAsync(RefreshAsync).FireAndForget(), null, interval, interval);
        await ReadAsync();
    }

    private async Task RefreshAsync()
    {
        if (_disposal.IsCancellationRequested)
            return;

        await ReadAsync();
        StateHasChanged();
    }

    private async Task ReadAsync()
    {
        var requestId = Request.Id;
        try
        {
            var progress = await Discovery.GetMediaRequestProgressAsync(requestId, _disposal.Token);
            if (requestId == Request.Id)
                _progress = progress;
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            // A read that fails keeps what is shown: the next one may answer.
        }
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
        _timer?.Dispose();
        GC.SuppressFinalize(this);
    }
}
