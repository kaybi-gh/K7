using System.Globalization;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class K7VirtualGrid<TItem> : IAsyncDisposable
{
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    [Parameter] public IList<TItem>? Items { get; set; }
    [Parameter] public ItemsProviderDelegate<TItem>? ItemsProvider { get; set; }
    [Parameter] public RenderFragment<TItem>? ItemTemplate { get; set; }
    /// <summary>
    /// Titles shown on the tiles of the glide (held D-pad key), by item index, null where the
    /// item is not loaded. The page can also fetch the pages of that range: the grid lands
    /// there when the key is released. ItemsProvider grids; <see cref="Items"/> grids use
    /// <see cref="GlideItemLabel"/>.
    /// </summary>
    [Parameter] public Func<int, int, IReadOnlyList<GlideTileLabel?>>? GlideLabels { get; set; }
    /// <summary>Title of an item on the tiles of the glide, for <see cref="Items"/> grids.</summary>
    [Parameter] public Func<TItem, GlideTileLabel?>? GlideItemLabel { get; set; }
    /// <summary>The glide shows the initial of the focused row (lists sorted by title).</summary>
    [Parameter] public bool GlideLetters { get; set; }
    [Parameter] public RenderFragment? EmptyContent { get; set; }
    [Parameter] public int ItemWidth { get; set; } = 160;
    [Parameter] public int Spacing { get; set; } = 6;
    [Parameter] public float AspectRatio { get; set; } = 1.5f;
    [Parameter] public MediaCardVariant PlaceholderVariant { get; set; } = MediaCardVariant.Poster;
    [Parameter] public int FooterHeight { get; set; } = 44;
    [Parameter] public int OverscanCount { get; set; } = 5;
    [Parameter] public bool SingleColumnOnMobile { get; set; }
    [Parameter] public int? MaxColumnCount { get; set; }
    [Parameter] public EventCallback OnNearEnd { get; set; }

    private ElementReference _gridRef;
    private Virtualize<List<TItem>>? _virtualizeRef;
    private readonly Dictionary<string, CachedProviderRows> _rowsCache = new();
    private IJSObjectReference? _module;
    private DotNetObjectReference<K7VirtualGrid<TItem>>? _dotnetRef;

    private int _containerWidth;
    private int _containerHeight;
    private int _lastColumnCount;
    private float _estimatedRowHeight = 300;
    private int _lastTotalRows;
    private bool _observing;
    private bool _disposed;
    private bool _pendingProviderRefresh;
    private bool _rowsShown;

    private List<List<TItem>> _rows = [];
    private bool _syncedGlideLetters;

    protected override void OnParametersSet()
    {
        if (_syncedGlideLetters != GlideLetters)
            SyncKeyNavExtent();

        if (Items is not null)
        {
            RebuildRows();
        }
        else if (_containerWidth > 0)
        {
            var cols = CalculateColumnCount();
            if (cols != _lastColumnCount)
            {
                _lastColumnCount = cols;
                _rowsCache.Clear();
            }
        }

        UpdateEstimatedRowHeight();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _module = await JSRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./_content/K7.Clients.Shared.UI/js/browseView.js");
        }

        if (!_observing && HasContent() && _module is not null)
        {
            // Register the observer even when width is still 0 so ResizeObserver can
            // deliver the first measure. Returning early without _observing left the
            // element stuck until an unrelated remount.
            _observing = true;
            _dotnetRef ??= DotNetObjectReference.Create(this);

            var initialWidth = await _module.InvokeAsync<int>("observeContainerWidth", _gridRef, _dotnetRef);
            if (initialWidth > 0 && _containerWidth == 0)
            {
                _containerWidth = initialWidth;
                UpdateEstimatedRowHeight();
                if (Items is not null)
                    RebuildRows();
                else
                    _lastColumnCount = CalculateColumnCount();
                _pendingProviderRefresh = ItemsProvider is not null;
                StateHasChanged();
            }

            await _module.InvokeVoidAsync(
                "initGridKeyNav",
                _gridRef,
                _estimatedRowHeight,
                _dotnetRef);
            SyncKeyNavExtent();
            try
            {
                await _module.InvokeVoidAsync("setVirtualKeyNavItemHeight", _gridRef, _estimatedRowHeight);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException)
            {
            }
        }

        await FlushPendingProviderRefreshAsync();
    }

    /// <summary>Tiles of the items in range for the glide (held D-pad key), null where unknown.</summary>
    [JSInvokable]
    public IReadOnlyList<GlideTileLabel?> OnGlideRangeAsync(int firstIndex, int count)
    {
        if (_disposed || firstIndex < 0 || count <= 0)
            return [];

        if (GlideLabels is not null)
            return GlideLabels(firstIndex, count);

        if (Items is null || GlideItemLabel is null)
            return [];

        var end = Math.Min(Items.Count, firstIndex + count);
        var labels = new List<GlideTileLabel?>(Math.Max(0, end - firstIndex));
        for (var i = firstIndex; i < end; i++)
            labels.Add(GlideItemLabel(Items[i]));
        return labels;
    }

    /// <summary>
    /// Jump index initial of a cell (lists sorted by title), read by browseView.js to light
    /// the letter of the focused title. Null when there is no letter to show.
    /// </summary>
    private string? GetCellInitial(TItem item) =>
        GlideLetters && GlideItemLabel is not null && item is not null
            ? GlideItemLabel(item)?.Initial
            : null;

    [JSInvokable]
    public Task OnVirtualScrollNearEnd()
    {
        if (_disposed || !OnNearEnd.HasDelegate)
            return Task.CompletedTask;

        return InvokeAsync(OnNearEnd.InvokeAsync);
    }

    [JSInvokable]
    public async Task OnContainerWidthChanged(int width, int height = 0)
    {
        if (_disposed || (width == _containerWidth && height == _containerHeight)) return;

        var isFirstMeasure = _containerWidth == 0;
        var previousRowHeight = _estimatedRowHeight;
        var wasCompact = IsCompactGrid;
        _containerWidth = width;
        _containerHeight = height;
        UpdateEstimatedRowHeight();

        var newCols = CalculateColumnCount();
        var colsChanged = newCols != _lastColumnCount || isFirstMeasure;
        var rowHeightChanged = Math.Abs(_estimatedRowHeight - previousRowHeight) >= 1f;
        var compactChanged = wasCompact != IsCompactGrid;
        // First layout for ItemsProvider mounts Virtualize only after width is known.
        var providerNeedsMount = ItemsProvider is not null && _virtualizeRef is null && _containerWidth > 0;

        if (colsChanged)
        {
            if (Items is not null)
            {
                RebuildRows();
            }

            _lastColumnCount = newCols;
            _rowsCache.Clear();
        }

        if (_virtualizeRef is not null && (colsChanged || rowHeightChanged || compactChanged || isFirstMeasure))
        {
            await _virtualizeRef.RefreshDataAsync();
        }
        else if (providerNeedsMount)
        {
            _pendingProviderRefresh = true;
        }

        if (colsChanged || rowHeightChanged || compactChanged || isFirstMeasure || providerNeedsMount)
        {
            if (_module is not null && rowHeightChanged)
            {
                try
                {
                    await _module.InvokeVoidAsync("setVirtualKeyNavItemHeight", _gridRef, _estimatedRowHeight);
                    SyncKeyNavExtent();
                }
                catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException)
                {
                }
            }

            await InvokeAsync(StateHasChanged);
        }
    }

    public async Task RefreshAsync()
    {
        _rowsCache.Clear();

        if (_virtualizeRef is not null)
        {
            await _virtualizeRef.RefreshDataAsync();
            return;
        }

        if (ItemsProvider is not null)
            _pendingProviderRefresh = true;
    }

    private async Task FlushPendingProviderRefreshAsync()
    {
        if (_disposed || !_pendingProviderRefresh || _virtualizeRef is null)
            return;

        _pendingProviderRefresh = false;
        await _virtualizeRef.RefreshDataAsync();
    }

    public void PatchLoadedSlots(Func<int, TItem> itemAtIndex)
    {
        if (_rowsCache.Count == 0)
            return;

        var changed = false;
        foreach (var cached in _rowsCache.Values)
        {
            var rowOffset = 0;
            foreach (var row in cached.Rows)
            {
                for (var c = 0; c < row.Count; c++)
                {
                    var absIndex = (cached.RowStart + rowOffset) * cached.Cols + c;
                    var next = itemAtIndex(absIndex);
                    if (Equals(row[c], next))
                        continue;

                    row[c] = next;
                    changed = true;
                }

                rowOffset++;
            }
        }

        if (changed)
            StateHasChanged();
    }

    public void ScrollToItemIndex(int itemIndex)
    {
        var cols = CalculateColumnCount();
        var rowIndex = itemIndex / cols;
        var scrollTop = rowIndex * _estimatedRowHeight;

        if (_module is not null)
        {
            _ = _module.InvokeVoidAsync("scrollTo", _gridRef, scrollTop);
        }
    }

    private async ValueTask<ItemsProviderResult<List<TItem>>> ProvideRowsAsync(
        ItemsProviderRequest request)
    {
        if (ItemsProvider is null) return default;

        var cols = CalculateColumnCount();
        var cacheKey = FormattableString.Invariant($"{cols}:{request.StartIndex}:{request.Count}");
        if (_rowsCache.TryGetValue(cacheKey, out var cached))
        {
            // Virtualize can re-ask a range it already mounted (fast scroll then stop).
            // Re-run the provider so cancelled / queued pages for this window start again
            // without replacing the cached row lists PatchLoadedSlots mutates.
            _ = ItemsProvider(
                new ItemsProviderRequest(request.StartIndex * cols, request.Count * cols, CancellationToken.None));
            return new ItemsProviderResult<List<TItem>>(cached.Rows, cached.TotalRows);
        }

        try
        {
            var itemStart = request.StartIndex * cols;
            var itemCount = request.Count * cols;

            var result = await ItemsProvider(
                new ItemsProviderRequest(itemStart, itemCount, request.CancellationToken));

            if (result.Items is null)
            {
                request.CancellationToken.ThrowIfCancellationRequested();
                return new ItemsProviderResult<List<TItem>>([], _lastTotalRows);
            }

            var rows = result.Items
                .Chunk(cols)
                .Select((chunk, i) => (List<TItem>)new IndexedRow(request.StartIndex + i, chunk))
                .ToList();

            var totalRows = result.TotalItemCount > 0
                ? (int)Math.Ceiling((double)result.TotalItemCount / cols)
                : _lastTotalRows;
            _lastColumnCount = cols;
            _lastTotalRows = totalRows;

            _rowsCache[cacheKey] = new CachedProviderRows
            {
                RowStart = request.StartIndex,
                Cols = cols,
                Rows = rows,
                TotalRows = totalRows
            };
            SyncKeyNavExtent();
            MarkRowsShown();
            return new ItemsProviderResult<List<TItem>>(rows, totalRows);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
    }

    private void MarkRowsShown()
    {
        if (_rowsShown)
            return;

        _rowsShown = true;
        _ = InvokeAsync(StateHasChanged);
    }

    private void RebuildRows()
    {
        if (Items is null || Items.Count == 0)
        {
            _rows = [];
            _lastTotalRows = 0;
            return;
        }

        var cols = CalculateColumnCount();
        var chunks = Items.Chunk(cols).ToList();

        if (_lastColumnCount == cols
            && _rows.Count > 0
            && _rows[0] is IndexedRow
            && chunks.Count >= _rows.Count)
        {
            var lastOld = _rows[^1];
            var lastChunk = chunks[_rows.Count - 1];
            if (lastOld.Count != lastChunk.Length)
            {
                lastOld.Clear();
                lastOld.AddRange(lastChunk);
            }

            for (var i = _rows.Count; i < chunks.Count; i++)
                _rows.Add(new IndexedRow(i, chunks[i]));

            _lastColumnCount = cols;
            _lastTotalRows = _rows.Count;
            SyncKeyNavExtent();
            return;
        }

        _lastColumnCount = cols;
        _rows = chunks
            .Select((chunk, i) => (List<TItem>)new IndexedRow(i, chunk))
            .ToList();
        _lastTotalRows = _rows.Count;
        SyncKeyNavExtent();
    }

    private int CalculateColumnCount()
    {
        if (SingleColumnOnMobile
            && _containerWidth > 0
            && _containerWidth < VirtualGridLayout.CompactBreakpoint)
        {
            return 1;
        }

        return VirtualGridLayout.CalculateColumnCount(
            _containerWidth, ItemWidth, Spacing, AspectRatio, MaxColumnCount, _containerHeight);
    }

    private int GetEffectiveSpacing() =>
        VirtualGridLayout.GetEffectiveSpacing(_containerWidth, Spacing, _containerHeight);

    private void UpdateEstimatedRowHeight()
    {
        var cols = CalculateColumnCount();
        var spacing = GetEffectiveSpacing();
        var actualItemWidth = _containerWidth > 0
            ? (_containerWidth - (cols - 1) * spacing) / cols
            : ItemWidth;

        if (IsCompactGrid)
        {
            const int compactRowGap = 8;
            var compactFooterHeight = FooterHeight == 0 ? 0 : Math.Max(FooterHeight, 56);
            _estimatedRowHeight = MathF.Floor(actualItemWidth * AspectRatio) + compactFooterHeight + compactRowGap;
            return;
        }

        _estimatedRowHeight = (float)Math.Floor(actualItemWidth * AspectRatio) + FooterHeight + spacing;
    }

    private bool IsCompactGrid => VirtualGridLayout.IsCompact(_containerWidth, _containerHeight);

    private int EffectiveSpacing => GetEffectiveSpacing();

    private string GridCssVars =>
        FormattableString.Invariant(
            $"--item-width: {ItemWidth}px; --grid-gap: {EffectiveSpacing}px; --row-height: {_estimatedRowHeight}px; --item-aspect: {AspectRatio.ToString(CultureInfo.InvariantCulture)}; --item-ratio: {MediaCardLayout.CssRatio(PlaceholderVariant)};");

    private string GetRowGridStyle(bool includeHeight = true)
    {
        var cols = CalculateColumnCount();
        var columns = $"grid-template-columns: repeat({cols}, minmax(0, 1fr));";
        return includeHeight
            ? $"{columns} height: {_estimatedRowHeight}px;"
            : columns;
    }

    private int FirstRowCount =>
        _containerHeight > 0 ? Math.Clamp((int)Math.Ceiling(_containerHeight / _estimatedRowHeight), 1, 6) : 3;

    private bool HasContent() =>
        Items is { Count: > 0 } || ItemsProvider is not null;

    public async ValueTask DisposeAsync()
    {
        _disposed = true;

        if (_module is not null)
        {
            try
            {
                if (_observing)
                {
                    await _module.InvokeVoidAsync("dispose", _gridRef);
                    await _module.InvokeVoidAsync("disposeGridKeyNav", _gridRef);
                }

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

    private object GetCellSlotKey(List<TItem> row, int column)
    {
        if (row is IndexedRow indexed)
            return indexed.RowIndex * CalculateColumnCount() + column;

        return CellKey(row[column]);
    }

    private static int GetRowIndex(List<TItem> row) =>
        row is IndexedRow indexed ? indexed.RowIndex : 0;

    private void SyncKeyNavExtent()
    {
        if (_module is null)
            return;

        _ = SyncKeyNavExtentAsync();
    }

    private async Task SyncKeyNavExtentAsync()
    {
        if (_module is null)
            return;

        try
        {
            _syncedGlideLetters = GlideLetters;
            await _module.InvokeVoidAsync(
                "setVirtualKeyNavExtent",
                _gridRef,
                _estimatedRowHeight,
                _lastTotalRows,
                GlideLetters);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException)
        {
        }
    }

    private static object CellKey(TItem item) =>
        item is UnloadedBrowseItem unloaded ? unloaded.SlotIndex : item!;

    private static readonly RowIndexComparer RowComparer = new();

    private sealed class RowIndexComparer : IEqualityComparer<List<TItem>>
    {
        public bool Equals(List<TItem>? x, List<TItem>? y) =>
            x is IndexedRow left && y is IndexedRow right && left.RowIndex == right.RowIndex;

        public int GetHashCode(List<TItem> obj) =>
            obj is IndexedRow indexed ? indexed.RowIndex : 0;
    }

    private sealed class IndexedRow : List<TItem>
    {
        public int RowIndex { get; }

        public IndexedRow(int rowIndex, IEnumerable<TItem> items)
            : base(items) =>
            RowIndex = rowIndex;
    }

    private sealed class CachedProviderRows
    {
        public int RowStart { get; init; }
        public int Cols { get; init; }
        public List<List<TItem>> Rows { get; init; } = [];
        public int TotalRows { get; init; }
    }
}
