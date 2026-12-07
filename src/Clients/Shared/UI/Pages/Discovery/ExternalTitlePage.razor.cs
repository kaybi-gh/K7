using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class ExternalTitlePage : IDisposable
{
    /// <summary>How often the progress of an approved request is read again while the page is open.</summary>
    public static readonly TimeSpan ProgressRefreshInterval = TimeSpan.FromSeconds(15);

    private readonly CancellationTokenSource _disposal = new();
    private readonly HashSet<string> _artistKinds = new(StringComparer.Ordinal) { MusicReleaseKinds.Album };
    private IReadOnlyList<ReleaseGroup> _releaseGroups = [];
    private ExternalTitleDetailsDto? _title;
    private MediaType? _mediaType;
    private Timer? _progressTimer;
    private ElementReference _scrollRoot;
    private bool _isLoading = true;
    private bool _watchlistEnabled;
    private bool _busy;
    private bool _artistOptionsOpen;
    private bool _artistFollow;
    private bool _artistUpcomingOnly;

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
        _title is { CatalogMediaId: { } mediaId } ? ExternalTitleRoutes.CatalogHref(_title.MediaType, mediaId) : "";

    private bool IsArtist => _title?.MediaType == MediaType.MusicArtist;

    protected override void OnInitialized() => HubClient.MediaRequestUpdated += OnMediaRequestUpdated;

    protected override async Task OnParametersSetAsync()
    {
        _mediaType = ExternalTitleRoutes.ParseKind(Kind);
        _isLoading = true;
        _title = null;
        _releaseGroups = [];
        _artistOptionsOpen = false;
        _artistFollow = false;
        _artistUpcomingOnly = false;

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

    private static string FormatDuration(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    private async Task LoadAsync()
    {
        if (_mediaType is not { } mediaType)
        {
            _title = null;
            _releaseGroups = [];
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

        _releaseGroups = GroupReleases(_title);
        SyncProgressTimer();
    }

    // What an artist released, one row per kind, the kinds in the order a request lists them.
    private List<ReleaseGroup> GroupReleases(ExternalTitleDetailsDto? title)
    {
        if (title is null || title.Releases.Count == 0)
            return [];

        string[] kinds = [.. MusicReleaseKinds.Requestable, MusicReleaseKinds.Other];
        return
        [
            .. kinds
                .Select(kind => new ReleaseGroup(
                    kind,
                    ReleaseGroupTitle(kind),
                    [.. title.Releases.Where(release => (release.ReleaseKind ?? MusicReleaseKinds.Other) == kind)]))
                .Where(group => group.Items.Count > 0)
        ];
    }

    private string ReleaseGroupTitle(string kind) => kind switch
    {
        MusicReleaseKinds.Album => L["ReleasesAlbums"],
        MusicReleaseKinds.Ep => L["ReleasesEps"],
        MusicReleaseKinds.Single => L["ReleasesSingles"],
        _ => L["ReleasesOther"]
    };

    private string ReleaseKindLabel(string kind) => kind switch
    {
        MusicReleaseKinds.Ep => L["ReleasesEps"],
        MusicReleaseKinds.Single => L["ReleasesSingles"],
        _ => L["ReleasesAlbums"]
    };

    private LocalizedString KindLabel(ExternalTitleDto title) => title.MediaType switch
    {
        MediaType.Serie => L["KindSerie"],
        MediaType.MusicArtist => L["KindArtist"],
        MediaType.MusicAlbum => title.ReleaseKind switch
        {
            MusicReleaseKinds.Ep => L["KindEp"],
            MusicReleaseKinds.Single => L["KindSingle"],
            MusicReleaseKinds.Other => L["KindOtherRelease"],
            _ => L["KindAlbum"]
        },
        _ => L["KindMovie"]
    };

    private void SetArtistKind(string kind, bool wanted)
    {
        if (wanted)
            _artistKinds.Add(kind);
        else
            _artistKinds.Remove(kind);
    }

    // The download moves while the page is open: its progress is read again until it ends.
    private void SyncProgressTimer()
    {
        // The albums of an artist keep arriving after the first one closed its request.
        var follow = _title is { CatalogMediaId: null, Request.Status: MediaRequestStatus.Approved }
            || (IsArtist && _title?.Request is { } request
                && (request.Status == MediaRequestStatus.Approved
                    || (request.Status == MediaRequestStatus.Available && request.AvailableAlbumCount < request.AlbumCount)));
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

    private Task OnRequestClickedAsync()
    {
        if (!IsArtist)
            return RequestAsync();

        _artistOptionsOpen = true;
        return Task.CompletedTask;
    }

    private Task RequestAsync() =>
        _title is null
            ? Task.CompletedTask
            : SendRequestAsync(() => DiscoveryService.CreateMediaRequestAsync(_title.MediaType, _title.ExternalId, _disposal.Token));

    private Task RequestArtistAsync()
    {
        if (_title is null || _artistKinds.Count == 0)
            return Task.CompletedTask;

        var options = new MediaRequestOptions
        {
            ReleaseKinds = MusicReleaseKinds.Normalize(_artistKinds),
            FollowNewReleases = _artistFollow,
            SkipBackCatalog = _artistFollow && _artistUpcomingOnly
        };
        return SendRequestAsync(() => DiscoveryService.CreateArtistRequestAsync(_title.ExternalId, options, _disposal.Token));
    }

    private async Task SendRequestAsync(Func<Task<MediaRequestResult>> send)
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            var result = await send();
            _artistOptionsOpen = false;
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

    private async Task UnfollowAsync(MediaRequestDto request)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await DiscoveryService.UnfollowArtistAsync(request.Id, _disposal.Token);
            Snackbar.Add(L["Unfollowed"], K7Severity.Success);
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

    /// <summary>The releases of one kind on the page of an artist.</summary>
    private sealed record ReleaseGroup(string Kind, string Title, IReadOnlyList<ExternalTitleDto> Items);
}
