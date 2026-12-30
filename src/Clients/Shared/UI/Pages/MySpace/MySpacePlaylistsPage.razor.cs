using K7.Clients.Shared.UI.Serialization;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace K7.Clients.Shared.UI.Pages.MySpace;

public partial class MySpacePlaylistsPage : IAsyncDisposable
{
    private const string FilterStorageKey = ListFilterKeys.MyPlaylists;
    private const int PageSize = 500;

    private List<MySpacePlaylistBrowseItem> _items = [];
    private bool _loading = true;
    private bool _showShared;
    private bool _canCreate;
    private MediaType? _mediaTypeFilter;
    private LibraryItemOrderingOption _selectedSort = LibraryItemOrderingOption.LastListenedDesc;
    private List<ButtonGroupOption<MediaType?>> _mediaTypeOptions = [];
    private bool _musicIntelligenceAvailable;
    private bool _selectionMode;
    private bool _deleting;
    private readonly HashSet<Guid> _selectedIds = [];
    private BrowseView<MySpacePlaylistBrowseItem>? _browseView;
    private K7DataTable<MySpacePlaylistBrowseItem>? _dataTable;
    private string? _activeSortKey = "lastListened";
    private K7SortDirection _activeSortDirection = K7SortDirection.Descending;
    private SelectionModeKeyboardBinder? _selectionKeys;

    private int OwnedCount => _items.Count(item => item.IsOwned);
    private int SelectedCount => _selectedIds.Count;
    private bool AllSelected => OwnedCount > 0 && _selectedIds.Count == OwnedCount;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilterStorage { get; set; } = default!;
    [Inject] private ISocialUserService SocialUserService { get; set; } = default!;
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;


    // TV: at most eight columns, as the library browse grid.
    private const int TvMaxColumns = 8;

    private bool _isTv;

    private int? TvMaxColumnCount => _isTv ? TvMaxColumns : null;

    protected override async Task OnInitializedAsync()
    {
        _isTv = (DeviceService.CachedDeviceType ?? await DeviceService.GetDeviceTypeAsync()) == DeviceType.TV;
        _selectionKeys = new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSelectionSelectAll));

        _mediaTypeOptions =
        [
            new(null, Label: L["All"]),
            new(MediaType.MusicTrack, Label: L["Music"]),
            new(MediaType.Movie, Label: L["FilterMovies"]),
            new(MediaType.SerieEpisode, Label: L["TVShows"])
        ];

        _canCreate = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
        await LoadPersistedFiltersAsync();
        (_activeSortKey, _activeSortDirection) = MySpaceLibraryBrowseSort.MapPlaylistOrderingToSortKey(_selectedSort);
        await LoadPlaylistsAsync();

        try
        {
            var status = await ServerPreferences.GetMusicIntelligenceStatusAsync();
            _musicIntelligenceAvailable = status?.IsAvailable ?? false;
        }
        catch
        {
            _musicIntelligenceAvailable = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_selectionKeys is not null)
            await _selectionKeys.DisposeAsync();
    }

    private async Task LoadPlaylistsAsync()
    {
        _loading = true;

        var result = await K7ServerService.GetPlaylistsAsync(
            pageSize: PageSize,
            mediaType: _mediaTypeFilter,
            orderBy: _selectedSort);
        var owned = result?.Items?.ToList() ?? [];

        IReadOnlyList<SharedPlaylistBrowseDto>? shared = null;
        if (_showShared)
            shared = await SocialUserService.GetSharedPlaylistsAsync();

        _items = MySpaceSharedBrowseHelper.BuildPlaylistItems(owned, shared, _mediaTypeFilter, _selectedSort).ToList();
        _loading = false;

        if (_dataTable is not null)
            await _dataTable.RefreshAsync();

        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private Task<K7DataTableResult<MySpacePlaylistBrowseItem>> LoadTableDataAsync(
        K7DataTableState<MySpacePlaylistBrowseItem> state, CancellationToken cancellationToken)
    {
        if (state.Count <= 0)
            return Task.FromResult(new K7DataTableResult<MySpacePlaylistBrowseItem>([], 0));

        var items = _items
            .Skip(state.StartIndex)
            .Take(state.Count)
            .ToList();

        return Task.FromResult(new K7DataTableResult<MySpacePlaylistBrowseItem>(items, _items.Count));
    }

    private async Task SetMediaTypeFilter(MediaType? mediaType)
    {
        ExitSelectionMode();
        _mediaTypeFilter = mediaType;
        await PersistFiltersAsync();
        await LoadPlaylistsAsync();
    }

    private async Task OnSortChanged(LibraryItemOrderingOption value)
    {
        if (value == _selectedSort)
            return;

        ExitSelectionMode();
        _selectedSort = value;
        (_activeSortKey, _activeSortDirection) = MySpaceLibraryBrowseSort.MapPlaylistOrderingToSortKey(value);
        await PersistFiltersAsync();
        await LoadPlaylistsAsync();
    }

    private async Task OnTableSortChanged(SortChangedEventArgs args)
    {
        _activeSortKey = args.SortKey;
        _activeSortDirection = args.Direction;

        var ordering = MySpaceLibraryBrowseSort.MapSortKeyToPlaylistOrdering(args.SortKey, args.Direction);
        if (ordering is not null && ordering != _selectedSort)
        {
            _selectedSort = ordering.Value;
            await PersistFiltersAsync();
            await LoadPlaylistsAsync();
            return;
        }

        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private async Task OnShowSharedChanged(bool value)
    {
        ExitSelectionMode();
        _showShared = value;
        await PersistFiltersAsync();
        await LoadPlaylistsAsync();
    }

    private void EnterSelectionMode()
    {
        _selectionMode = true;
        _selectedIds.Clear();
        _dataTable?.InvalidateLayout();
        _ = _selectionKeys?.SetEnabledAsync(true);
    }

    private void ExitSelectionMode()
    {
        _selectionMode = false;
        _selectedIds.Clear();
        _dataTable?.InvalidateLayout();
        _ = _selectionKeys?.SetEnabledAsync(false);
    }

    private void ToggleSelection(Guid id)
    {
        if (!_selectedIds.Remove(id))
            _selectedIds.Add(id);

        _dataTable?.Rerender();
    }

    private void ToggleSelectAll()
    {
        if (AllSelected)
            _selectedIds.Clear();
        else
            SelectAll();

        _dataTable?.Rerender();
    }

    private void SelectAll()
    {
        _selectedIds.Clear();
        foreach (var item in _items)
        {
            if (item.IsOwned)
                _selectedIds.Add(item.Id);
        }
    }

    private void OnSelectionEscape()
    {
        if (_deleting)
            return;

        ExitSelectionMode();
    }

    private void OnSelectionSelectAll()
    {
        if (!_selectionMode || _deleting)
            return;

        SelectAll();
        _dataTable?.Rerender();
    }

    private bool IsSelected(Guid id) => _selectedIds.Contains(id);

    private void OnSelectKeyDown(KeyboardEventArgs e, Guid id)
    {
        if (e.Key is not ("Enter" or " "))
            return;

        ToggleSelection(id);
    }

    private void OnPlaylistActivated(MySpacePlaylistBrowseItem item)
    {
        if (_selectionMode && item.IsOwned)
            ToggleSelection(item.Id);
        else
            NavigateToPlaylist(item);
    }

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (_selectedIds.Count == 0 || _deleting)
            return;

        var count = _selectedIds.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        _deleting = true;
        var failed = 0;

        try
        {
            foreach (var id in _selectedIds.ToList())
            {
                var item = _items.FirstOrDefault(p => p.Id == id && p.IsOwned);
                if (item is null)
                    continue;

                try
                {
                    if (item.Playlist.IsDynamicPlaylist)
                        await K7ServerService.DeleteDynamicPlaylistAsync(id);
                    else
                        await K7ServerService.DeletePlaylistAsync(id);
                }
                catch
                {
                    failed++;
                }
            }
        }
        finally
        {
            _deleting = false;
        }

        ExitSelectionMode();
        await LoadPlaylistsAsync();

        if (failed == 0)
            Snackbar.Add(string.Format(L["DeleteSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["DeleteSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["DeleteSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }

    private void NavigateToPlaylist(MySpacePlaylistBrowseItem item) =>
        NavigationManager.NavigateTo(GetPlaylistHref(item));

    private void OnColumnPickerRequested() =>
        _dataTable?.ToggleColumnPicker();

    private async Task LoadPersistedFiltersAsync()
    {
        try
        {
            var state = await PageFilterStorage.LoadAsync(FilterStorageKey, UiPageFilterJsonContext.Default.MySpacePlaylistsFilterState);
            if (state is null)
                return;

            if (state.MediaType is int mediaTypeValue && Enum.IsDefined(typeof(MediaType), mediaTypeValue))
                _mediaTypeFilter = (MediaType)mediaTypeValue;

            if (Enum.IsDefined(typeof(LibraryItemOrderingOption), state.Sort))
                _selectedSort = (LibraryItemOrderingOption)state.Sort;

            _showShared = state.ShowShared;
        }
        catch
        {
            // Non-critical
        }
    }

    private async Task PersistFiltersAsync()
    {
        try
        {
            await PageFilterStorage.SaveAsync(
                FilterStorageKey,
                new MySpacePlaylistsFilterState((int?)_mediaTypeFilter, (int)_selectedSort, _showShared), UiPageFilterJsonContext.Default.MySpacePlaylistsFilterState);
        }
        catch
        {
            // Non-critical
        }
    }

    private string GetSortLabel(LibraryItemOrderingOption option) =>
        MySpaceLibraryBrowseSort.GetLabel(option, LibrarySortL);

    private async Task OpenCreatePlaylistDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<CreatePlaylistDialog>(L["NewPlaylistTitle"], null, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
            await LoadPlaylistsAsync();
    }

    private async Task OpenCreateDynamicPlaylistDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<DynamicPlaylistDialog>(L["DynamicPlaylist"], null, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: Guid id })
        {
            try { await K7ServerService.EvaluateDynamicPlaylistAsync(id); } catch { }
            NavigationManager.NavigateTo($"/dynamic-playlists/{id}");
        }
    }

    private async Task OpenSmartPlaylistDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<SmartPlaylistDialog>(L["SmartPlaylist"], null, options);
        await dialog.Result;
    }

    private string GetPlaylistHref(MySpacePlaylistBrowseItem item)
    {
        if (item.Owner is { IsFederated: true } owner)
            return SocialUserNavigation.GetProfileHref(owner);

        return item.Playlist.IsDynamicPlaylist
            ? $"/dynamic-playlists/{item.Id}"
            : $"/playlists/{item.Id}";
    }

    private string GetPlaylistSubtitle(MySpacePlaylistBrowseItem item)
    {
        var playlist = item.Playlist;
        var parts = new List<string> { $"{playlist.ItemCount} {GetItemLabel(playlist.MediaType)}" };
        if (playlist.LastListenedAt is { } lastListened)
            parts.Add(FormatLastListened(lastListened));
        if (item.Owner is { } owner)
            parts.Add(MySpaceSharedBrowseHelper.FormatOwner(owner));
        return string.Join(" · ", parts);
    }

    private string GetPlaylistItemCountLabel(LitePlaylistDto playlist) =>
        $"{playlist.ItemCount} {GetItemLabel(playlist.MediaType)}";

    private string FormatLastListenedOrDash(DateTimeOffset? lastListenedAt) =>
        lastListenedAt is { } lastListened ? FormatLastListened(lastListened) : "-";

    private string GetOwnerLabel(MySpacePlaylistBrowseItem item) =>
        item.Owner is { } owner ? MySpaceSharedBrowseHelper.FormatOwner(owner) : L["OwnerMe"];

    private string GetItemLabel(MediaType mediaType) => mediaType switch
    {
        MediaType.MusicTrack => L["Tracks"],
        MediaType.Movie => L["Movies"],
        MediaType.SerieEpisode => L["Episodes"],
        _ => L["Items"]
    };

    private string FormatLastListened(DateTimeOffset dateTime)
    {
        var diff = DateTimeOffset.UtcNow - dateTime.ToUniversalTime();
        if (diff.TotalMinutes < 1)
            return L["LastListenedJustNow"];
        if (diff.TotalMinutes < 60)
            return L["LastListenedMinutes", (int)diff.TotalMinutes];
        if (diff.TotalHours < 24)
            return L["LastListenedHours", (int)diff.TotalHours];
        return L["LastListenedDays", (int)diff.TotalDays];
    }

    internal sealed record MySpacePlaylistsFilterState(int? MediaType, int Sort, bool ShowShared = false);
}
