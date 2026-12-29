using K7.Clients.Shared.Serialization;
using System.Text.Json;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.UI.Components;

[CascadingTypeParameter(nameof(TItem))]
public partial class K7DataTable<TItem> : IAsyncDisposable
{
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private ILogger<K7DataTable<TItem>> Logger { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Parameter] public IList<TItem>? Items { get; set; }
    [Parameter] public Func<K7DataTableState<TItem>, CancellationToken, Task<K7DataTableResult<TItem>>>? ServerData { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string? ActiveSortKey { get; set; }
    [Parameter] public K7SortDirection ActiveSortDirection { get; set; } = K7SortDirection.Ascending;
    [Parameter] public EventCallback<SortChangedEventArgs> OnSortChanged { get; set; }
    [Parameter] public EventCallback<TItem> OnRowClick { get; set; }
    /// <summary>
    /// Height of every line, in pixels: Virtualize and the glide count on it, so the cells must
    /// fit in it. A TV draws its text and buttons larger, see <see cref="TvRowHeight"/>.
    /// </summary>
    [Parameter] public float RowHeight { get; set; } = 48;

    /// <summary>Height of the lines on a TV, 64 or <see cref="RowHeight"/> when not set.</summary>
    [Parameter] public float? TvRowHeight { get; set; }
    [Parameter] public int OverscanCount { get; set; } = 10;
    [Parameter] public bool ShowToolbar { get; set; } = true;
    [Parameter] public bool Surface { get; set; } = true;
    [Parameter] public string? Height { get; set; }

    /// <summary>
    /// When set, the columns hidden through the column picker are stored on the device
    /// (IDeviceStorageService) under this key and hidden again on the next visit.
    /// </summary>
    [Parameter] public string? PersistenceKey { get; set; }

    /// <summary>
    /// Minimum width in pixels kept for each column without a fixed width. When set, the table
    /// gets a minimum width (fixed columns + this value per flexible column) and scrolls
    /// horizontally on narrow screens instead of drawing the columns on top of each other.
    /// </summary>
    [Parameter] public int? FlexColumnMinWidth { get; set; }
    [Parameter] public Func<TItem, string?>? RowId { get; set; }
    [Parameter] public Func<TItem, string?>? RowClass { get; set; }

    /// <summary>
    /// Title of a line for the glide of a held D-pad key (see K7VirtualGrid). Without it, a held
    /// key moves line by line.
    /// </summary>
    [Parameter] public Func<TItem, GlideTileLabel?>? GlideItemLabel { get; set; }

    /// <summary>The glide lights the initial of the line on the jump index (sorted by title).</summary>
    [Parameter] public bool GlideLetters { get; set; }

    /// <summary>
    /// Width in pixels of the picture at the start of a line, for the lines not loaded yet: they
    /// are drawn with one. None when not set.
    /// </summary>
    [Parameter] public int? PictureWidth { get; set; }

    private readonly record struct IndexedRow(TItem Item, int Index);

    private const double TvColumnScale = 1.3;
    private static readonly IndexComparer RowComparer = new();

    private sealed class IndexComparer : IEqualityComparer<IndexedRow>
    {
        public bool Equals(IndexedRow x, IndexedRow y) => x.Index == y.Index;

        public int GetHashCode(IndexedRow obj) => obj.Index;
    }

    private readonly List<K7DataColumn<TItem>> _columns = [];
    private IReadOnlyList<K7DataColumn<TItem>> _visibleColumns = [];
    private IReadOnlyList<K7DataColumn<TItem>> _hideableColumns = [];
    private Virtualize<IndexedRow>? _virtualizeRef;
    private List<IndexedRow>? _indexedItems;
    private bool _columnPickerOpen;
    private bool _columnPickerLayerPushed;
    private ElementReference _columnPickerDropdown;
    private ElementReference _scrollRef;
    private DotNetObjectReference<LayerCloseCallback>? _columnPickerCloseRef;
    private IJSObjectReference? _browseViewModule;
    private bool _keyNavInitialized;
    private HashSet<string>? _storedHiddenColumns;
    private string? _storedHiddenColumnsKey;
    private bool _disposed;
    private bool _needsRender = true;
    private bool _answered;
    private bool _pendingVirtualizeRefresh;
    private string? _prevSortKey;
    private K7SortDirection _prevSortDirection;
    private IList<TItem>? _prevItems;
    // Lines read from ServerData for the current sort, by position.
    private readonly Dictionary<int, TItem> _loadedRows = [];
    private int? _loadedTotal;
    private int _loadedVersion;
    private (string? Key, K7SortDirection Direction) _loadedSort;
    private bool _glideFetching;
    private DotNetObjectReference<K7DataTable<TItem>>? _selfRef;
    private (int Total, bool Letters, float RowHeight)? _syncedExtent;

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(_prevItems, Items))
        {
            _prevItems = Items;
            _indexedItems = Items?.Select((item, index) => new IndexedRow(item, index)).ToList();
            _needsRender = true;
            _pendingVirtualizeRefresh = true;
        }
    }

    protected override bool ShouldRender()
    {
        if (_prevSortKey != ActiveSortKey || _prevSortDirection != ActiveSortDirection)
        {
            _prevSortKey = ActiveSortKey;
            _prevSortDirection = ActiveSortDirection;
            InvalidateServerDataCache();
            _needsRender = true;
        }

        if (!_needsRender)
        {
            return false;
        }
        _needsRender = false;
        return true;
    }

    public void ToggleColumnPicker()
    {
        if (_columnPickerOpen)
            CloseColumnPickerAsync().FireAndForget(Logger);
        else
            OpenColumnPicker();
    }

    private void OpenColumnPicker()
    {
        _columnPickerOpen = true;
        _needsRender = true;
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Not on the first render with ServerData: Virtualize asks for its lines by itself, and a refresh
        // then makes it skip the request for the real height. Rows answered at once (already read by
        // the page) stopped at the first ten, over skeleton lines that never loaded.
        if (_pendingVirtualizeRefresh && _virtualizeRef is not null)
        {
            _pendingVirtualizeRefresh = false;
            await _virtualizeRef.RefreshDataAsync();
        }

        if (!_disposed && !_keyNavInitialized && HasContent())
        {
            _browseViewModule ??= await JSRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./_content/K7.Clients.Shared.UI/js/browseView.js");
            if (GlideItemLabel is not null)
                _selfRef ??= DotNetObjectReference.Create(this);
            await _browseViewModule.InvokeVoidAsync("initTableKeyNav", _scrollRef, EffectiveRowHeight, _selfRef);
            _keyNavInitialized = true;
        }

        await SyncKeyNavExtentAsync();

        if (!_columnPickerOpen || ShowToolbar || _columnPickerLayerPushed)
        {
            return;
        }

        try
        {
            _columnPickerLayerPushed = true;
            _columnPickerCloseRef?.Dispose();
            _columnPickerCloseRef = DotNetObjectReference.Create(new LayerCloseCallback(OnColumnPickerLayerClosed));
            await SpatialNav.PushLayerAsync(_columnPickerDropdown, "popover", new SpatialNavLayerOptions
            {
                OnClose = _columnPickerCloseRef
            });
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            _columnPickerLayerPushed = false;
        }
    }

    private async Task CloseColumnPickerAsync()
    {
        if (!_columnPickerOpen)
        {
            return;
        }

        _columnPickerOpen = false;

        if (!ShowToolbar && _columnPickerLayerPushed)
        {
            await CloseColumnPickerLayerAsync();
        }

        _needsRender = true;
        StateHasChanged();
    }

    private async Task CloseColumnPickerLayerAsync()
    {
        _columnPickerLayerPushed = false;
        _columnPickerCloseRef?.Dispose();
        _columnPickerCloseRef = null;

        try
        {
            await SpatialNav.PopLayerAsync(_columnPickerDropdown);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    private void OnColumnPickerLayerClosed()
    {
        InvokeAsync(() =>
        {
            if (!_columnPickerOpen)
            {
                return Task.CompletedTask;
            }

            _columnPickerOpen = false;
            _columnPickerLayerPushed = false;
            _columnPickerCloseRef?.Dispose();
            _columnPickerCloseRef = null;
            _needsRender = true;
            StateHasChanged();
            return Task.CompletedTask;
        }).FireAndForget(Logger);
    }

    private Task OnColumnPickerBackdropClick() => CloseColumnPickerAsync();

    private Task OnColumnPickerCloseClick() => CloseColumnPickerAsync();

    public async ValueTask DisposeAsync()
    {
        _disposed = true;

        if (_columnPickerOpen && !ShowToolbar)
        {
            await CloseColumnPickerLayerAsync();
        }

        _columnPickerCloseRef?.Dispose();
        _selfRef?.Dispose();

        if (_browseViewModule is not null)
        {
            try
            {
                if (_keyNavInitialized)
                    await _browseViewModule.InvokeVoidAsync("disposeTableKeyNav", _scrollRef);

                await _browseViewModule.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _browseViewModule = null;
    }

    private bool HasContent() =>
        Items is { Count: > 0 } || ServerData is not null;

    internal void AddColumn(K7DataColumn<TItem> column)
    {
        if (!_columns.Contains(column))
        {
            // Applied as the column registers, before the first render: no flash of a
            // column the user had hidden.
            if (column.Hideable && column.IsVisible && StoredHiddenColumns.Contains(column.ColumnKey))
                column.SetVisible(false);

            _columns.Add(column);
            UpdateColumnCaches();
            _needsRender = true;
            StateHasChanged();
        }
    }

    internal void RemoveColumn(K7DataColumn<TItem> column)
    {
        _columns.Remove(column);
        UpdateColumnCaches();
    }

    public async Task RefreshAsync()
    {
        InvalidateServerDataCache();

        if (_virtualizeRef is not null)
        {
            await _virtualizeRef.RefreshDataAsync();
            // RefreshDataAsync reloads the rows but does not render them: without this the
            // table keeps showing the old rows (removed item still listed) until a scroll.
            _needsRender = true;
            StateHasChanged();
            return;
        }

        if (ServerData is not null)
        {
            _pendingVirtualizeRefresh = true;
            _needsRender = true;
            StateHasChanged();
        }
    }

    public void InvalidateLayout()
    {
        UpdateColumnCaches();
        Rerender();
    }

    public void Rerender()
    {
        _needsRender = true;
        StateHasChanged();
    }

    private async ValueTask<ItemsProviderResult<IndexedRow>> ProvideItemsAsync(
        ItemsProviderRequest request)
    {
        if (ServerData is null) return default;

        if (GetLoadedRange(request.StartIndex, request.Count) is { } loaded)
            return loaded;

        try
        {
            var range = await LoadRangeAsync(request.StartIndex, request.Count, request.CancellationToken);
            MarkAnswered();
            return range;
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            return default;
        }
        catch
        {
            MarkAnswered();
            throw;
        }
    }

    /// <summary>No answer yet: the lines to come are drawn in their place.</summary>
    private bool IsWaiting => ServerData is not null && _indexedItems is null && !_answered;

    private void MarkAnswered()
    {
        if (_answered)
            return;

        _answered = true;
        _ = InvokeAsync(Rerender);
    }

    private async Task<ItemsProviderResult<IndexedRow>> LoadRangeAsync(
        int startIndex, int count, CancellationToken cancellationToken)
    {
        var version = _loadedVersion;
        var state = new K7DataTableState<TItem>(startIndex, count, ActiveSortKey, ActiveSortDirection);
        var result = await ServerData!(state, cancellationToken);
        var rows = result.Items
            .Select((item, offset) => new IndexedRow(item, startIndex + offset))
            .ToList();

        // Another sort or a refresh came in the meantime: these lines are not kept.
        if (version == _loadedVersion)
        {
            foreach (var row in rows)
                _loadedRows[row.Index] = row.Item;
            _loadedTotal = result.TotalItemCount;
            await SyncKeyNavExtentAsync();
        }

        return new ItemsProviderResult<IndexedRow>(rows, result.TotalItemCount);
    }

    private ItemsProviderResult<IndexedRow>? GetLoadedRange(int startIndex, int count)
    {
        if (_loadedSort != (ActiveSortKey, ActiveSortDirection))
        {
            InvalidateServerDataCache();
            return null;
        }

        if (_loadedTotal is not { } total)
            return null;

        var end = Math.Min(total, startIndex + count);
        var rows = new List<IndexedRow>(Math.Max(0, end - startIndex));
        for (var index = startIndex; index < end; index++)
        {
            if (!_loadedRows.TryGetValue(index, out var item))
                return null;

            rows.Add(new IndexedRow(item, index));
        }

        return new ItemsProviderResult<IndexedRow>(rows, total);
    }

    /// <summary>
    /// Titles of the lines in range for the glide (held D-pad key), null where not loaded yet.
    /// Reads the missing ones for the next call.
    /// </summary>
    [JSInvokable]
    public IReadOnlyList<GlideTileLabel?> OnGlideRangeAsync(int firstIndex, int count)
    {
        if (_disposed || GlideItemLabel is null || firstIndex < 0 || count <= 0)
            return [];

        var total = _indexedItems?.Count ?? _loadedTotal ?? 0;
        var end = Math.Min(total, firstIndex + count);
        var labels = new List<GlideTileLabel?>(Math.Max(0, end - firstIndex));
        var firstMissing = -1;
        for (var index = firstIndex; index < end; index++)
        {
            if (_indexedItems is not null)
            {
                labels.Add(GlideItemLabel(_indexedItems[index].Item));
            }
            else if (_loadedRows.TryGetValue(index, out var item))
            {
                labels.Add(GlideItemLabel(item));
            }
            else
            {
                labels.Add(null);
                if (firstMissing < 0)
                    firstMissing = index;
            }
        }

        // One read at a time: the glide asks again, further on, before a slow one ends.
        if (firstMissing >= 0 && !_glideFetching && ServerData is not null)
            FetchForGlideAsync(firstMissing, count).FireAndForget(Logger);

        return labels;
    }

    private async Task FetchForGlideAsync(int firstIndex, int count)
    {
        _glideFetching = true;
        try
        {
            await LoadRangeAsync(firstIndex, count, CancellationToken.None);
        }
        finally
        {
            _glideFetching = false;
        }
    }

    /// <summary>Puts a line right under the titles of the columns, loaded or not.</summary>
    public async Task ScrollToItemIndexAsync(int itemIndex)
    {
        if (_disposed || _browseViewModule is null)
            return;

        try
        {
            await _browseViewModule.InvokeVoidAsync("scrollTo", _scrollRef, itemIndex * EffectiveRowHeight);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException)
        {
        }
    }

    private async Task SyncKeyNavExtentAsync()
    {
        if (_disposed || !_keyNavInitialized || _browseViewModule is null)
            return;

        var extent = (_indexedItems?.Count ?? _loadedTotal ?? 0, GlideLetters, EffectiveRowHeight);
        if (_syncedExtent == extent)
            return;

        _syncedExtent = extent;
        try
        {
            await _browseViewModule.InvokeVoidAsync("setVirtualKeyNavExtent", _scrollRef, EffectiveRowHeight, extent.Item1, GlideLetters);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException)
        {
        }
    }

    /// <summary>Jump index initial of a line, read by browseView.js to light its letter.</summary>
    private string? GetRowInitial(TItem item) =>
        GlideLetters && GlideItemLabel is not null ? GlideItemLabel(item)?.Initial : null;

    private string GetRowClass(IndexedRow row) =>
        RowClass?.Invoke(row.Item) ?? "";

    // Virtualize is position-based; business RowId keys collide when the same item
    // appears twice (overlapping page fetches / live list shifts during fast scroll).
    private object GetRowKey(IndexedRow row) => row.Index;

    private async Task OnHeaderClick(K7DataColumn<TItem> column)
    {
        if (column.SortKey is null) return;

        var direction = column.SortKey == ActiveSortKey
            ? ActiveSortDirection is K7SortDirection.Ascending
                ? K7SortDirection.Descending
                : K7SortDirection.Ascending
            : K7SortDirection.Ascending;

        await OnSortChanged.InvokeAsync(new SortChangedEventArgs(column.SortKey, direction));
        await RefreshAsync();
    }

    private async Task OnRowClicked(TItem item)
    {
        await OnRowClick.InvokeAsync(item);
    }

    private void ToggleColumnVisibility(K7DataColumn<TItem> column)
    {
        column.SetVisible(!column.IsVisible);
        UpdateColumnCaches();
        _needsRender = true;
        StateHasChanged();
        SaveHiddenColumns();
    }

    private HashSet<string> StoredHiddenColumns
    {
        get
        {
            // The key can change while the component is reused (another library group).
            if (_storedHiddenColumns is not null && _storedHiddenColumnsKey == PersistenceKey)
                return _storedHiddenColumns;

            _storedHiddenColumnsKey = PersistenceKey;
            _storedHiddenColumns = PersistenceKey is { } key && ReadHiddenColumnsMap().TryGetValue(key, out var hidden)
                ? [.. hidden]
                : [];
            return _storedHiddenColumns;
        }
    }

    internal bool IsStoredHidden(string columnKey) => StoredHiddenColumns.Contains(columnKey);

    private Dictionary<string, string[]> ReadHiddenColumnsMap()
    {
        try
        {
            var json = DeviceStorage.Get(PreferenceKeys.DATA_TABLE_HIDDEN_COLUMNS);
            return string.IsNullOrEmpty(json)
                ? []
                : JsonSerializer.Deserialize(json, ClientJsonContext.Default.DictionaryStringStringArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void SaveHiddenColumns()
    {
        if (PersistenceKey is not { } key)
            return;

        // Columns switched off by their Visible parameter keep whatever was stored for them.
        var hidden = _hideableColumns
            .Where(column => column.VisibleParameter
                ? !column.IsVisible
                : StoredHiddenColumns.Contains(column.ColumnKey))
            .Select(column => column.ColumnKey)
            .Distinct()
            .ToArray();
        _storedHiddenColumns = [.. hidden];

        var map = ReadHiddenColumnsMap();
        if (hidden.Length == 0)
            map.Remove(key);
        else
            map[key] = hidden;

        DeviceStorage.Set(PreferenceKeys.DATA_TABLE_HIDDEN_COLUMNS, JsonSerializer.Serialize(map, ClientJsonContext.Default.DictionaryStringStringArray));
    }

    private string GetSortIcon(K7DataColumn<TItem> column)
    {
        if (column.SortKey is null || column.SortKey != ActiveSortKey)
        {
            return Phosphor.CaretUpDown;
        }

        return ActiveSortDirection is K7SortDirection.Ascending
            ? Phosphor.SortAscending
            : Phosphor.SortDescending;
    }

    private async Task OnRowKeyDown(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs e, TItem item)
    {
        if (e.Key is "Enter" or " ")
        {
            await OnRowClicked(item);
        }
    }

    private void UpdateColumnCaches()
    {
        _visibleColumns = _columns.Where(column => column.IsVisible).ToList();
        _hideableColumns = _columns.Where(column => column.Hideable).ToList();
    }

    private string ScrollContainerStyle
    {
        get
        {
            var parts = new List<string>
            {
                FormattableString.Invariant($"--k7-data-table-row-height: {EffectiveRowHeight}px")
            };

            if (PictureWidth is { } pictureWidth)
            {
                parts.Add(FormattableString.Invariant($"--k7-data-table-picture-width: {pictureWidth}px"));
                parts.Add(FormattableString.Invariant($"--k7-data-table-picture-room: {pictureWidth + 12}px"));
            }

            if (Height is not null)
            {
                parts.Add(FormattableString.Invariant($"height: {Height}"));
                parts.Add("flex: none");
            }

            return string.Join("; ", parts);
        }
    }

    private string? TableStyle
    {
        get
        {
            if (FlexColumnMinWidth is not { } flexMinWidth)
                return null;

            var minWidth = 0d;
            foreach (var column in _visibleColumns)
            {
                minWidth += TryReadPixels(ColumnWidth(column), out var pixels) ? pixels : flexMinWidth;
            }

            return FormattableString.Invariant($"min-width: {minWidth}px");
        }
    }

    // The text of a television is larger: a width in pixels follows it, or the headers touch.
    private string? ColumnWidth(K7DataColumn<TItem> column) =>
        DeviceService.CachedDeviceType is DeviceType.TV && TryReadPixels(column.Width, out var pixels)
            ? FormattableString.Invariant($"{Math.Round(pixels * TvColumnScale)}px")
            : column.Width;

    private static bool TryReadPixels(string? width, out double pixels)
    {
        pixels = 0;
        return width is not null
            && width.EndsWith("px", StringComparison.Ordinal)
            && double.TryParse(width.AsSpan(0, width.Length - 2), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out pixels);
    }

    private float EffectiveRowHeight =>
        DeviceService.CachedDeviceType is DeviceType.TV
            ? TvRowHeight ?? Math.Max(RowHeight, 64)
            : RowHeight;

    private string RowStyle => FormattableString.Invariant($"height: {EffectiveRowHeight}px; max-height: {EffectiveRowHeight}px");

    private void InvalidateServerDataCache()
    {
        _loadedRows.Clear();
        _loadedTotal = null;
        _loadedVersion++;
        _loadedSort = (ActiveSortKey, ActiveSortDirection);
    }
}
