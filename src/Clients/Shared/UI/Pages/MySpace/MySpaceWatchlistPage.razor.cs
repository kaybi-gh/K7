using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace K7.Clients.Shared.UI.Pages.MySpace;

public partial class MySpaceWatchlistPage : IAsyncDisposable
{
    private readonly CancellationTokenSource _disposal = new();
    private readonly HashSet<Guid> _selectedIds = [];
    private List<WatchlistBrowseItem> _items = [];
    private List<WatchlistBrowseItem> _requests = [];
    private List<WatchlistBrowseItem> _shown = [];
    private List<ButtonGroupOption<WatchlistView>> _viewOptions = [];
    private BrowseView<WatchlistBrowseItem>? _browseView;
    private SelectionModeKeyboardBinder? _selectionKeys;
    private WatchlistView _view = WatchlistView.Watchlist;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _watchlistEnabled;
    private bool _requestsEnabled;
    private bool _discoverEnabled;
    private bool _selectionMode;
    private bool _removing;

    private enum WatchlistView
    {
        Watchlist,
        Requests
    }

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private K7HubClient HubClient { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    // Requests made while they were allowed stay listed after the administrator turns them off.
    private bool NothingToShow => !_isLoading && !_watchlistEnabled && !_requestsEnabled && _requests.Count == 0;

    private bool ViewsShown => _watchlistEnabled && (_requestsEnabled || _requests.Count > 0);

    private bool AllSelected => _shown.Count > 0 && _selectedIds.Count == _shown.Count;

    protected override async Task OnInitializedAsync()
    {
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        _selectionKeys = new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSelectionSelectAll));
        _viewOptions =
        [
            new ButtonGroupOption<WatchlistView>(WatchlistView.Watchlist, L["Watchlist"]),
            new ButtonGroupOption<WatchlistView>(WatchlistView.Requests, L["Requests"])
        ];

        await LoadPageAsync();
    }

    private async Task RetryAsync()
    {
        _loadFailed = false;
        _isLoading = true;
        await LoadPageAsync();
    }

    private async Task LoadPageAsync()
    {
        try
        {
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _watchlistEnabled = availability.WatchlistEnabled;
            _requestsEnabled = availability.RequestsEnabled;
            _discoverEnabled = availability.DiscoverEnabled;
            if (!_watchlistEnabled)
                _view = WatchlistView.Requests;

            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // Without what is switched on the page cannot tell "off" from "down".
            _loadFailed = true;
        }

        _isLoading = false;
    }

    public async ValueTask DisposeAsync()
    {
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        await _disposal.CancelAsync();
        _disposal.Dispose();
        if (_selectionKeys is not null)
            await _selectionKeys.DisposeAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _requests = [.. (await DiscoveryService.GetMyMediaRequestsAsync(_disposal.Token)).Select(WatchlistBrowseItem.From)];
            _items = _watchlistEnabled
                ? [.. (await DiscoveryService.GetMyWatchlistAsync(_disposal.Token)).Select(WatchlistBrowseItem.From)]
                : [];
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["LoadFailed"], K7Severity.Error);
        }

        await ShowAsync();
    }

    // The grid is given a new list each time: it does not watch the one it has.
    private async Task ShowAsync()
    {
        _shown = [.. _view == WatchlistView.Requests ? _requests : _items];
        _selectedIds.IntersectWith(_shown.Select(item => item.Id));
        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private async Task SetViewAsync(WatchlistView view)
    {
        if (view == _view)
            return;

        _view = view;
        await ShowAsync();
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status) =>
        InvokeAsync(async () =>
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
        }).FireAndForget();

    private async Task RemoveAsync(WatchlistBrowseItem item)
    {
        if (!await TryRemoveAsync(item))
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }

        _items.Remove(item);
        await ShowAsync();
        StateHasChanged();
    }

    private async Task<bool> TryRemoveAsync(WatchlistBrowseItem item)
    {
        try
        {
            await DiscoveryService.RemoveFromWatchlistAsync(item.MediaType, item.ExternalId, _disposal.Token);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private async Task CancelRequestAsync(MediaRequestDto request)
    {
        try
        {
            await DiscoveryService.DeleteMediaRequestAsync(request.Id, _disposal.Token);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }

        _requests.RemoveAll(item => item.Id == request.Id);
        await ShowAsync();
        StateHasChanged();
    }

    private async Task UnfollowAsync(MediaRequestDto request)
    {
        try
        {
            await DiscoveryService.UnfollowArtistAsync(request.Id, _disposal.Token);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }

        Snackbar.Add(L["Unfollowed"], K7Severity.Success);
        await LoadAsync();
        StateHasChanged();
    }

    // The reason of a refusal first, then how far a whole artist is or that it is followed,
    // else the artist of an album.
    private string? RequestSubtitle(MediaRequestDto request)
    {
        if (request.Status == MediaRequestStatus.Declined && !string.IsNullOrWhiteSpace(request.DeclineReason))
            return request.DeclineReason;

        if (request.MediaType == MediaType.MusicArtist && request.AlbumCount > 0)
            return string.Format(L["AlbumsProgress"], request.AvailableAlbumCount, request.AlbumCount);

        return request.IsFollowing ? L["Following"] : request.Subtitle;
    }

    // The menu of a card calls this from outside the page: the page has to render itself.
    private void EnterSelectionMode(Guid? firstId)
    {
        _selectionMode = true;
        _selectedIds.Clear();
        if (firstId is { } id)
            _selectedIds.Add(id);

        _ = _selectionKeys?.SetEnabledAsync(true);
        StateHasChanged();
    }

    private void ExitSelectionMode()
    {
        _selectionMode = false;
        _selectedIds.Clear();
        _ = _selectionKeys?.SetEnabledAsync(false);
    }

    private void ToggleSelection(Guid id)
    {
        if (!_selectedIds.Remove(id))
            _selectedIds.Add(id);
    }

    private void ToggleSelectAll()
    {
        if (AllSelected)
            _selectedIds.Clear();
        else
            SelectAll();
    }

    private void SelectAll() => _selectedIds.UnionWith(_shown.Select(item => item.Id));

    private void OnSelectionEscape()
    {
        if (_removing)
            return;

        ExitSelectionMode();
        StateHasChanged();
    }

    private void OnSelectionSelectAll()
    {
        if (!_selectionMode || _removing)
            return;

        SelectAll();
        StateHasChanged();
    }

    private void OnSelectKeyDown(KeyboardEventArgs e, Guid id)
    {
        if (e.Key is "Enter" or " ")
            ToggleSelection(id);
    }

    private async Task RemoveSelectedAsync()
    {
        if (_selectedIds.Count == 0 || _removing)
            return;

        _removing = true;
        var selected = _items.Where(item => _selectedIds.Contains(item.Id)).ToList();
        var failed = 0;
        try
        {
            foreach (var item in selected)
            {
                if (await TryRemoveAsync(item))
                    _items.Remove(item);
                else
                    failed++;
            }
        }
        finally
        {
            _removing = false;
        }

        ExitSelectionMode();
        await ShowAsync();

        if (failed == 0)
            Snackbar.Add(string.Format(L["RemoveSelectedSuccess"], selected.Count), K7Severity.Success);
        else
            Snackbar.Add(string.Format(L["RemoveSelectedPartial"], selected.Count - failed, failed), K7Severity.Warning);
    }
}
