using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class BrowseView<TItem> : IAsyncDisposable
{
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private ILogger<BrowseView<TItem>> Logger { get; set; } = default!;

    [Parameter] public IList<TItem>? Items { get; set; }
    [Parameter] public ItemsProviderDelegate<TItem>? ItemsProvider { get; set; }
    [Parameter] public bool Loading { get; set; }
    /// <summary>
    /// While loading, the view or the shape of the cards is not known yet: nothing is drawn, not
    /// even the skeleton, which would change shape under the eye.
    /// </summary>
    [Parameter] public bool ShapePending { get; set; }
    /// <summary>The controls of the toolbar depend on an answer still to come: they show together, at their place.</summary>
    [Parameter] public bool ToolbarPending { get; set; }
    [Parameter] public bool HasMore { get; set; }
    [Parameter] public Func<Task>? OnLoadMore { get; set; }

    [Parameter] public RenderFragment<TItem>? GridTemplate { get; set; }
    /// <summary>ItemsProvider grids: titles for the glide of a held D-pad key (see K7VirtualGrid).</summary>
    [Parameter] public Func<int, int, IReadOnlyList<GlideTileLabel?>>? GridGlideLabels { get; set; }
    /// <summary>Items grids: title of an item for the glide of a held D-pad key.</summary>
    [Parameter] public Func<TItem, GlideTileLabel?>? GridGlideItemLabel { get; set; }
    /// <summary>The glide of the grid shows the initial of the focused row (sorted by title).</summary>
    [Parameter] public bool GridGlideLetters { get; set; }
    [Parameter] public bool GridEnabled { get; set; } = true;
    /// <summary>
    /// Card of the grid with wide pictures: 16:9, with the title on them. Null hides the choice
    /// between posters and wide pictures. Both use the same surface, so they share the loaded items.
    /// </summary>
    [Parameter] public RenderFragment<TItem>? GalleryTemplate { get; set; }
    [Parameter] public RenderFragment<TItem>? ListTemplate { get; set; }
    [Parameter] public RenderFragment? TableHeaderContent { get; set; }
    [Parameter] public RenderFragment? TableColgroupContent { get; set; }
    [Parameter] public RenderFragment<BrowseViewTableRowContext<TItem>>? TableRowTemplate { get; set; }
    [Parameter] public RenderFragment? TableContent { get; set; }
    [Parameter] public RenderFragment? ToolbarContent { get; set; }
    [Parameter] public RenderFragment? ToolbarSecondaryContent { get; set; }
    /// <summary>
    /// Phones: the view modes move from the toolbar to a "more" menu, so the toolbar holds on
    /// one line. <see cref="MobileMenuContent"/> adds entries under them.
    /// </summary>
    [Parameter] public bool MobileMenuEnabled { get; set; }
    [Parameter] public string? MobileMenuTitle { get; set; }
    [Parameter] public RenderFragment? MobileMenuContent { get; set; }
    /// <summary>
    /// What the list shows, as <see cref="K7MenuItem"/> entries with a <see cref="K7MenuItem.Checked"/>
    /// state: a menu next to the view modes, or a section of the "more" menu on phones.
    /// </summary>
    [Parameter] public RenderFragment? OptionsContent { get; set; }
    [Parameter] public RenderFragment? LoadingContent { get; set; }
    [Parameter] public RenderFragment? EmptyContent { get; set; }
    [Parameter] public EventCallback OnColumnPickerRequested { get; set; }

    [Parameter] public IReadOnlyList<string>? JumpIndexLabels { get; set; }
    [Parameter] public EventCallback<string> OnJumpRequested { get; set; }

    /// <summary>
    /// Brings a line of <see cref="TableContent"/> up. The table shows the jump index when set.
    /// </summary>
    [Parameter] public Func<int, Task>? ScrollTableTo { get; set; }

    [Parameter] public string PersistenceKey { get; set; } = "default";
    [Parameter] public string Class { get; set; } = "";
    [Parameter] public BrowseViewMode DefaultMode { get; set; } = BrowseViewMode.Grid;
    [Parameter] public int DefaultItemWidth { get; set; } = 160;
    [Parameter] public int DefaultSpacing { get; set; } = 6;
    [Parameter] public float ListItemHeight { get; set; } = 64;
    [Parameter] public float? GridItemAspectRatio { get; set; } = 1.5f;
    [Parameter] public MediaCardVariant GridCardVariant { get; set; } = MediaCardVariant.Poster;
    [Parameter] public int GridFooterHeight { get; set; } = 44;
    [Parameter] public int OverscanCount { get; set; } = 5;
    [Parameter] public bool DisableViewModePersistence { get; set; }
    [Parameter] public bool SingleColumnOnMobile { get; set; }
    [Parameter] public bool ShowBackToTop { get; set; } = true;
    [Parameter] public int? MaxColumnCount { get; set; }
    [Parameter] public int? TotalItemCount { get; set; }
    [Parameter] public EventCallback<BrowseViewMode> ViewModeChanged { get; set; }

    private K7VirtualGrid<TItem>? _gridComponentRef;
    private K7VirtualList<TItem>? _listComponentRef;
    private ElementReference _sentinelRef;
    private ElementReference _tableScrollRef;
    private IJSObjectReference? _module;
    private DotNetObjectReference<BrowseView<TItem>>? _dotnetRef;

    private BrowseViewMode _currentMode;
    private BrowseViewMode _followedMode;
    private bool _modeChosen;
    private bool _widePictures;
    private List<ButtonGroupOption<bool>> _pictureOptions = [];
    private List<BrowseViewMode> _availableModes = [];
    private List<ButtonGroupOption<BrowseViewMode>> _modeOptions = [];
    private bool _hasColumnPicker;
    private bool _initialized;
    private bool _isMobileViewport;
    private int _itemWidth;
    private int _spacing;
    private bool _disposed;
    private bool _sentinelObserving;
    private bool _loadingMore;
    private bool _tableKeyNavInitialized;
    private int? _totalItemCount;
    private List<BrowseViewTableRowContext<TItem>>? _tableRows;

    protected override void OnInitialized()
    {
        _currentMode = DefaultMode;
        _followedMode = DefaultMode;
        _itemWidth = DefaultItemWidth;
        _spacing = DefaultSpacing;
        _availableModes = BuildAvailableModes();
        _modeOptions = BuildModeOptions();
        _pictureOptions = [new(false, S["GridPicturesPosters"]), new(true, S["GridPicturesWide"])];
        _hasColumnPicker = OnColumnPickerRequested.HasDelegate;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _module = await JSRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./_content/K7.Clients.Shared.UI/js/browseView.js");

            _dotnetRef ??= DotNetObjectReference.Create(this);

            var saved = await _module.InvokeAsync<BrowseViewSettings?>("getSettings", PersistenceKey);
            if (!DisableViewModePersistence && saved is not null)
            {
                _currentMode = saved.Mode;
                _modeChosen = true;
            }

            _widePictures = _currentMode is BrowseViewMode.Gallery || saved is { WidePictures: true };

            _isMobileViewport = await _module.InvokeAsync<bool>("observeViewport", _dotnetRef);
            ApplyMobileModeRestrictions();

            _initialized = true;
            StateHasChanged();
            return;
        }

        if (!_sentinelObserving && HasMore && OnLoadMore is not null && !Loading && Items is { Count: > 0 }
            && (!IsGridSurface || GridItemAspectRatio is null))
        {
            _sentinelObserving = true;
            await StartObservingSentinel();
        }

        if (!_disposed
            && !_tableKeyNavInitialized
            && _module is not null
            && _currentMode is BrowseViewMode.Table
            && TableContent is null
            && TableHeaderContent is not null
            && TableRowTemplate is not null
            && !IsEmpty
            && !Loading)
        {
            await _module.InvokeVoidAsync("initTableKeyNav", _tableScrollRef, 48f);
            _tableKeyNavInitialized = true;
        }
    }

    protected override void OnParametersSet()
    {
        if (DisableViewModePersistence)
            _currentMode = DefaultMode;
        else if (DefaultMode != _followedMode && !_modeChosen)
        {
            // The setting behind the default changed while the page is open.
            _currentMode = DefaultMode;
            _widePictures = false;
        }

        _followedMode = DefaultMode;

        // A page that keeps the mode itself may restore it after the first render.
        _widePictures |= _currentMode is BrowseViewMode.Gallery;

        _tableRows = Items?.Select((item, index) => new BrowseViewTableRowContext<TItem>
        {
            Item = item,
            Index = index
        }).ToList();

        _itemWidth = DefaultItemWidth;
        ApplyMobileModeRestrictions();
        _hasColumnPicker = OnColumnPickerRequested.HasDelegate;

        if (Items is not null)
        {
            _totalItemCount = Items.Count;
        }
        else if (TableContent is not null && _currentMode is BrowseViewMode.Table)
        {
            _totalItemCount = null;
        }
    }

    private async Task SetViewModeAsync(BrowseViewMode mode)
    {
        // Back to the grid: with the pictures it had.
        if (mode is BrowseViewMode.Grid && _widePictures && GalleryAvailable)
            mode = BrowseViewMode.Gallery;

        await ApplyViewModeAsync(mode);
    }

    private Task SetWidePicturesAsync(bool wide)
    {
        _widePictures = wide;
        return ApplyViewModeAsync(wide ? BrowseViewMode.Gallery : BrowseViewMode.Grid);
    }

    private async Task ApplyViewModeAsync(BrowseViewMode mode)
    {
        if (mode == _currentMode) return;
        _modeChosen = true;

        if (_tableKeyNavInitialized && _module is not null && _currentMode is BrowseViewMode.Table)
        {
            try
            {
                await _module.InvokeVoidAsync("disposeTableKeyNav", _tableScrollRef);
            }
            catch (JSDisconnectedException)
            {
            }

            _tableKeyNavInitialized = false;
        }

        _currentMode = mode;
        if (ViewModeChanged.HasDelegate)
            await ViewModeChanged.InvokeAsync(mode);

        // Also when the page keeps the mode itself: it does not know the pictures of a grid it left.
        await SaveSettingsAsync();
    }

    private bool IsMode(BrowseViewMode mode) => _currentMode == mode;

    private bool GalleryAvailable =>
        GridEnabled && GridTemplate is not null && GalleryTemplate is not null && GridItemAspectRatio is not null;

    // Falls back to the posters without forgetting the choice: the titles may still be loading.
    private bool IsGallery => _currentMode is BrowseViewMode.Gallery && GalleryAvailable;

    /// <summary>The mode the buttons show: the grid is one mode, whatever its pictures.</summary>
    private BrowseViewMode ShownMode => IsGridSurface ? BrowseViewMode.Grid : _currentMode;

    private bool ShowPictureChoice => IsGridSurface && GalleryAvailable;

    /// <summary>Posters and wide pictures are the same surface, with other cards and columns.</summary>
    private bool IsGridSurface => _currentMode is BrowseViewMode.Grid or BrowseViewMode.Gallery;

    private bool ShowMobileMenu =>
        MobileMenuEnabled && _isMobileViewport && (_availableModes.Count > 1 || ShowPictureChoice || MobileMenuHasMore);

    private bool MobileMenuHasMore => MobileMenuContent is not null || OptionsContent is not null;

    private RenderFragment<TItem> TileTemplate => IsGallery ? GalleryTemplate! : GridTemplate!;

    // The columns and the row height come from the first measure of the grid: another shape is another grid.
    private (bool, MediaCardVariant) TileKey => (IsGallery, GridCardVariant);

    private MediaCardVariant TileVariant => IsGallery ? MediaCardVariant.Backdrop : GridCardVariant;

    private float TileAspectRatio =>
        IsGallery ? MediaCardLayout.GridAspectRatio(MediaCardVariant.Backdrop) : GridItemAspectRatio!.Value;

    private int TileWidth => IsGallery ? MediaCardLayout.GridItemWidth(MediaCardVariant.Backdrop) : _itemWidth;

    // The own lines of the view, or those of the tables pages bring (a picture, two lines of text).
    private float SkeletonRowHeight =>
        _currentMode is not BrowseViewMode.Table ? ListItemHeight : TableContent is null ? 48 : 64;

    private float? SkeletonAspectRatio => GridItemAspectRatio is null ? null : TileAspectRatio;

    /// <summary>The picture of a line, by its height: a poster, a wide still or a cover.</summary>
    private (int Width, int Height) ListPicture => ListItemHeight switch
    {
        >= 100 => (64, 96),
        >= 80 => (120, 68),
        _ => (48, 48)
    };

    public void PatchGridSlots(Func<int, TItem> itemAtIndex) =>
        _gridComponentRef?.PatchLoadedSlots(itemAtIndex);

    /// <summary>
    /// After background pages land, swap grid placeholders in place and re-query the
    /// list window so UnloadedBrowseItem rows become real items without scrolling.
    /// </summary>
    public async Task ResolvePlaceholdersAsync(Func<int, TItem> itemAtIndex)
    {
        _gridComponentRef?.PatchLoadedSlots(itemAtIndex);
        if (_listComponentRef is not null)
            await _listComponentRef.RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        switch (_currentMode)
        {
            case BrowseViewMode.Grid or BrowseViewMode.Gallery when _gridComponentRef is not null:
                await _gridComponentRef.RefreshAsync();
                break;
            case BrowseViewMode.List when _listComponentRef is not null:
                await _listComponentRef.RefreshAsync();
                break;
        }
    }

    public void ScrollToItemIndex(int itemIndex)
    {
        switch (_currentMode)
        {
            case BrowseViewMode.Grid or BrowseViewMode.Gallery when _gridComponentRef is not null:
                _gridComponentRef.ScrollToItemIndex(itemIndex);
                break;
            case BrowseViewMode.List when _listComponentRef is not null:
                _ = _listComponentRef.ScrollToItemIndex(itemIndex);
                break;
            case BrowseViewMode.Table when ScrollTableTo is not null:
                _ = ScrollTableTo(itemIndex);
                break;
        }
    }

    private bool IsEmpty => EffectiveItemCount is 0 && !Loading && _initialized;

    private int? EffectiveItemCount => TotalItemCount ?? _totalItemCount;

    private bool UseProvider => ItemsProvider is not null;

    // A class, not ".browse-view:has(.k7-jump-index)": that :has() made every DOM change in
    // the app re-check the browse view's cells (about 20 ms a frame on a TV box).
    private bool ShowJumpIndex => JumpIndexLabels is { Count: > 0 }
        && (_currentMode is not BrowseViewMode.Table || ScrollTableTo is not null);

    private async ValueTask<ItemsProviderResult<TItem>> WrappedItemsProvider(ItemsProviderRequest request)
    {
        if (ItemsProvider is null) return default;

        var result = await ItemsProvider(request);
        var prevCount = _totalItemCount;
        _totalItemCount = result.TotalItemCount;

        if (_totalItemCount != prevCount)
        {
            await InvokeAsync(StateHasChanged);
        }

        return result;
    }

    [JSInvokable]
    public Task OnViewportChanged(bool isMobile)
    {
        if (_disposed) return Task.CompletedTask;

        if (_isMobileViewport == isMobile) return Task.CompletedTask;

        _isMobileViewport = isMobile;
        ApplyMobileModeRestrictions();
        return InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task OnSentinelVisible()
    {
        if (_disposed || _loadingMore || OnLoadMore is null || !HasMore) return;

        _loadingMore = true;
        try
        {
            await InvokeAsync(async () =>
            {
                await OnLoadMore();
                StateHasChanged();
            });
        }
        finally
        {
            _loadingMore = false;
        }
    }

    private async Task StartObservingSentinel()
    {
        if (_module is null) return;
        _dotnetRef ??= DotNetObjectReference.Create(this);

        await _module.InvokeVoidAsync("observeSentinel", _sentinelRef, _dotnetRef);
    }

    private async Task SaveSettingsAsync()
    {
        if (_module is null) return;
        var settings = new BrowseViewSettings
        {
            Mode = _currentMode,
            WidePictures = _widePictures
        };
        await _module.InvokeVoidAsync("saveSettings", PersistenceKey, settings);
    }

    private void ApplyMobileModeRestrictions()
    {
        _availableModes = BuildAvailableModes();
        _modeOptions = BuildModeOptions();

        if (_isMobileViewport && _currentMode is BrowseViewMode.Table)
        {
            _currentMode = _availableModes.Contains(BrowseViewMode.Grid)
                ? BrowseViewMode.Grid
                : _availableModes.Count > 0 ? _availableModes[0] : DefaultMode;
            SaveSettingsAsync().FireAndForget(Logger);
        }
        else if (!_availableModes.Contains(ShownMode) && _availableModes.Count > 0)
        {
            _currentMode = _availableModes[0];
        }
    }

    private List<BrowseViewMode> BuildAvailableModes()
    {
        var modes = new List<BrowseViewMode>();
        if (GridEnabled && GridTemplate is not null) modes.Add(BrowseViewMode.Grid);
        if (!_isMobileViewport
            && (TableContent is not null || (TableHeaderContent is not null && TableRowTemplate is not null)))
        {
            modes.Add(BrowseViewMode.Table);
        }

        if (ListTemplate is not null && !(_isMobileViewport && SingleColumnOnMobile))
        {
            modes.Add(BrowseViewMode.List);
        }

        return modes;
    }

    private List<ButtonGroupOption<BrowseViewMode>> BuildModeOptions() =>
        _availableModes.Select(m => new ButtonGroupOption<BrowseViewMode>(m, Icon: GetModeIcon(m))).ToList();

    private async Task OnColumnPickerClicked()
    {
        await OnColumnPickerRequested.InvokeAsync();
    }

    private static string GetModeIcon(BrowseViewMode mode) => mode switch
    {
        BrowseViewMode.Grid => Phosphor.SquaresFour,
        BrowseViewMode.Table => Phosphor.Table,
        BrowseViewMode.List => Phosphor.ListBullets,
        _ => Phosphor.SquaresFour
    };

    private string GetModeLabel(BrowseViewMode mode) => mode switch
    {
        BrowseViewMode.Table => S["ViewModeTable"],
        BrowseViewMode.List => S["ViewModeList"],
        _ => S["ViewModeGrid"]
    };

    public async ValueTask DisposeAsync()
    {
        _disposed = true;

        if (_module is not null)
        {
            try
            {
                if (_dotnetRef is not null)
                {
                    await _module.InvokeVoidAsync("disposeViewport", _dotnetRef);
                }

                if (_tableKeyNavInitialized)
                {
                    await _module.InvokeVoidAsync("disposeTableKeyNav", _tableScrollRef);
                }

                await _module.InvokeVoidAsync("disposeSentinel");
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _module = null;
        _dotnetRef?.Dispose();
        _dotnetRef = null;
    }

    private sealed class BrowseViewSettings
    {
        public BrowseViewMode Mode { get; set; }
        public bool WidePictures { get; set; }
    }
}
