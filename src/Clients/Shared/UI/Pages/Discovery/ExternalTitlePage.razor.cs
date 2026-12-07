using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class ExternalTitlePage : IDisposable
{
    /// <summary>How often the progress of an approved request is read again while the page is open.</summary>
    public static readonly TimeSpan ProgressRefreshInterval = TimeSpan.FromSeconds(15);

    private readonly CancellationTokenSource _disposal = new();
    private ExternalTitleDetailsDto? _title;
    private MediaType? _mediaType;
    private Timer? _progressTimer;
    private ElementReference _scrollRoot;
    private bool _isLoading = true;
    private bool _watchlistEnabled;
    private bool _busy;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private K7HubClient HubClient { get; set; } = default!;

    [Inject] private IDeviceService DeviceService { get; set; } = default!;

    [Inject] private IExternalLinkService ExternalLinkService { get; set; } = default!;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IAmbientThemeService AmbientThemeService { get; set; } = default!;

    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;

    [Parameter] public string Kind { get; set; } = "";

    [Parameter] public string ExternalId { get; set; } = "";

    private string CatalogHref =>
        _title is null ? "" : ExternalTitleRoutes.Href(_title.MediaType, _title.ExternalId, _title.CatalogMediaId);

    protected override void OnInitialized() => HubClient.MediaRequestUpdated += OnMediaRequestUpdated;

    protected override async Task OnParametersSetAsync()
    {
        _mediaType = ExternalTitleRoutes.ParseKind(Kind);
        _isLoading = true;
        _title = null;

        try
        {
            _watchlistEnabled = (await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token)).WatchlistEnabled;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _isLoading = false;
        PerfTrace.Mark("ExternalTitle", "ready");
    }

    public void Dispose()
    {
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        _progressTimer?.Dispose();
        _disposal.Cancel();
        _disposal.Dispose();
    }

    private async Task LoadAsync()
    {
        if (_mediaType is not { } mediaType)
        {
            _title = null;
            return;
        }

        try
        {
            _title = await DiscoveryService.GetExternalTitleAsync(mediaType, ExternalId, _disposal.Token);
        }
        catch (HttpRequestException)
        {
            _title = null;
        }

        SyncProgressTimer();
    }

    // The download moves while the page is open: its progress is read again until it ends.
    private void SyncProgressTimer()
    {
        var follow = _title is { CatalogMediaId: null, Request.Status: MediaRequestStatus.Approved };
        if (!follow)
        {
            _progressTimer?.Dispose();
            _progressTimer = null;
            return;
        }

        _progressTimer ??= new Timer(
            _ => InvokeAsync(RefreshAsync).FireAndForget(),
            null,
            ProgressRefreshInterval,
            ProgressRefreshInterval);
    }

    private async Task RefreshAsync()
    {
        if (_disposal.IsCancellationRequested)
            return;

        try
        {
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        StateHasChanged();
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status)
    {
        if (mediaType == _mediaType && string.Equals(externalId, ExternalId, StringComparison.Ordinal))
            InvokeAsync(RefreshAsync).FireAndForget();
    }

    private async Task ToggleWatchlistAsync()
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            if (_title.InWatchlist)
                await DiscoveryService.RemoveFromWatchlistAsync(_title.MediaType, _title.ExternalId, _disposal.Token);
            else
                await DiscoveryService.AddToWatchlistAsync(_title.MediaType, _title.ExternalId, _disposal.Token);

            _title = _title with { InWatchlist = !_title.InWatchlist };
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    // The title has no media on the server, so there is no theme song of its own to interrupt.
    private Task OpenTrailerAsync() =>
        _title is null
            ? Task.CompletedTask
            : TrailerDialogHelper.OpenAsync(
                _title.Trailers,
                Guid.Empty,
                L["Trailer"],
                DeviceService,
                ExternalLinkService,
                DialogService,
                AmbientThemeService,
                UserPreferencesService,
                Snackbar,
                S,
                _disposal.Token);

    private async Task RequestAsync()
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            var result = await DiscoveryService.CreateMediaRequestAsync(_title.MediaType, _title.ExternalId, _disposal.Token);
            if (result.Succeeded)
            {
                Snackbar.Add(
                    result.Request!.Status == MediaRequestStatus.Pending ? L["RequestSentPending"] : L["RequestSent"],
                    K7Severity.Success);
            }
            else
            {
                Snackbar.Add(RefusalMessage(result.ErrorCode), K7Severity.Warning);
            }

            await LoadAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private string RefusalMessage(string? errorCode) => errorCode switch
    {
        MediaRequestErrorCodes.AlreadyInCatalog => L["ErrorAlreadyInCatalog"],
        MediaRequestErrorCodes.AlreadyRequested => L["ErrorAlreadyRequested"],
        MediaRequestErrorCodes.QuotaExceeded => L["ErrorQuotaExceeded"],
        _ => L["ErrorNotAllowed"]
    };
}
