using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

/// <summary>
/// A page with a list read on scroll and the sheet of one item. Holds what these pages share: the
/// filters in the address and on the device, the search delay, the item on the sheet, the place in
/// the list when the sheet closes, and the selection of several items.
/// </summary>
/// <typeparam name="TItem">A line of the list.</typeparam>
/// <typeparam name="TFilters">The search, the filters and the sort. A record: they compare by value.</typeparam>
public abstract class PagedSheetPage<TItem, TFilters> : ComponentBase, IAsyncDisposable
    where TItem : class
    where TFilters : class
{
    private const int SearchDelayMs = 300;

    private readonly HashSet<string> _selectedKeys = [];
    private PagedListLoader<TItem>? _reading;
    private string? _shownKey;
    private string? _firstKey;
    private int _returnToIndex = -1;
    private bool _pendingQuerySync;
    private CancellationTokenSource? _searchDelay;
    private SelectionModeKeyboardBinder? _selectionKeys;

    [Inject] protected NavigationManager Navigation { get; set; } = default!;
    [Inject] protected IPageFilterStorage PageFilterStorage { get; set; } = default!;
    [Inject] protected ISpatialNavService SpatialNav { get; set; } = default!;

    /// <summary>Address of the list, without its filters.</summary>
    protected abstract string ListPath { get; }

    /// <summary>Where the filters are remembered on the device.</summary>
    protected abstract string FilterStorageKey { get; }

    protected abstract JsonTypeInfo<TFilters> FilterTypeInfo { get; }

    /// <summary>What the page shows when nothing is chosen.</summary>
    protected abstract TFilters DefaultFilters { get; }

    /// <summary>Key of the item in the address. Null shows the list, plus its first item on wide screens.</summary>
    protected abstract string? OpenKey { get; }

    protected TFilters Filters { get; private set; } = default!;
    protected string SearchText { get; private set; } = "";
    protected PagedListLoader<TItem>? Loader { get; private set; }

    /// <summary>Set by the markup with <c>@@ref</c>, to come back to the item a sheet showed.</summary>
    protected K7PagedEntityList<TItem>? List { get; set; }

    protected int TotalCount => Loader?.TotalCount ?? 0;
    protected bool IsLoading { get; private set; } = true;
    protected bool LoadFailed { get; private set; }

    /// <summary>The item on the sheet.</summary>
    protected TItem? Detail { get; private set; }

    /// <summary>The item of the address does not exist, or cannot be read.</summary>
    protected bool DetailMissing { get; private set; }

    /// <summary>Key of the item on the sheet: the one of the address, else the first of the list.</summary>
    protected string? CurrentKey => OpenKey ?? _firstKey;

    protected bool IsDetailOpen => OpenKey is not null && !DetailMissing;

    protected bool SelectionMode { get; private set; }
    protected bool Selecting { get; private set; }

    /// <summary>An action runs on the selection: it cannot change meanwhile.</summary>
    protected bool SelectionBusy { get; set; }

    protected int SelectedCount => _selectedKeys.Count;
    protected bool AllSelected => TotalCount > 0 && _selectedKeys.Count >= SelectableCount;
    protected IReadOnlyCollection<string> SelectedKeys => _selectedKeys;

    /// <summary>Items a "select all" picks. Fewer than the list when some cannot be selected.</summary>
    protected int SelectableCount { get; private set; }

    protected abstract string KeyOf(TItem item);

    protected abstract PagedListLoader<TItem> CreateLoader(TFilters filters);

    /// <summary>
    /// The filters as query parameters, every key present: null for the ones that change nothing.
    /// </summary>
    protected abstract IReadOnlyDictionary<string, string?> ToQuery(TFilters filters);

    protected abstract TFilters FromQuery(IReadOnlyDictionary<string, string> query);

    protected abstract string? GetSearch(TFilters filters);

    protected abstract TFilters WithSearch(TFilters filters, string? search);

    /// <summary>Default filters with the sort left as it is.</summary>
    protected abstract TFilters ClearFilters(TFilters filters);

    /// <summary>Reads an item the list has not read. Null when it does not exist.</summary>
    protected abstract Task<TItem?> ReadItemAsync(string key);

    /// <summary>Lines of the list only carry a part of the item: the sheet always reads it.</summary>
    protected virtual bool ListItemsArePartial => false;

    /// <summary>The filters narrow the list, the sort aside.</summary>
    protected bool HasActiveFilter => !Equals(ClearFilters(Filters), Filters);

    /// <summary>What the device remembers of the filters, for a page that leaves some out.</summary>
    protected virtual TFilters ToRemember(TFilters filters) => filters;

    protected virtual bool CanSelect(TItem item) => true;

    /// <summary>What the page needs beside the list. Runs along with its first load.</summary>
    protected virtual Task LoadContextAsync() => Task.CompletedTask;

    /// <summary>False when the page has nothing to list, a feature being off for instance.</summary>
    protected virtual Task<bool> CanLoadAsync() => Task.FromResult(true);

    /// <summary>The sheet shows another item, or none.</summary>
    protected virtual Task OnDetailChangedAsync(TItem? item) => Task.CompletedTask;

    protected virtual void OnSelectionFailed(Exception exception)
    {
    }

    protected override async Task OnInitializedAsync()
    {
        Filters = DefaultFilters;

        // A link with filters wins over the remembered ones, and does not replace them.
        var query = PageFilterUrlSync.GetQuery(Navigation);
        if (ToQuery(DefaultFilters).Keys.Any(key => !string.IsNullOrEmpty(query.GetValueOrDefault(key))))
        {
            Filters = FromQuery(query);
        }
        else if (await LoadRememberedFiltersAsync() is { } remembered)
        {
            Filters = remembered;
            _pendingQuerySync = true;
        }

        SearchText = GetSearch(Filters) ?? "";

        if (!await CanLoadAsync())
        {
            _pendingQuerySync = false;
            IsLoading = false;
            return;
        }

        await Task.WhenAll(LoadListAsync(), LoadContextAsync());
        IsLoading = false;
        await LoadDetailAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        // Where the sheet is its own screen, the list was hidden and lost its place.
        if (OpenKey is null && _shownKey is { } closed)
            _returnToIndex = Loader?.IndexOf(closed) ?? -1;
        _shownKey = OpenKey;

        // The first load reads the sheet itself, once the list is known.
        if (!IsLoading && Loader is not null)
            await LoadDetailAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (IsLoading)
            return;

        if (_pendingQuerySync)
        {
            _pendingQuerySync = false;
            PageFilterUrlSync.SetQuery(Navigation, ToQuery(Filters));
        }

        if (_returnToIndex >= 0 && List is { IsListShown: true } list)
        {
            var index = _returnToIndex;
            _returnToIndex = -1;
            await list.ScrollToItemAsync(index);
        }
    }

    public virtual async ValueTask DisposeAsync()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        if (_selectionKeys is not null)
            await _selectionKeys.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected static T? ParseEnum<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;

    protected static bool? ParseBool(string? value) => bool.TryParse(value, out var parsed) ? parsed : null;

    protected static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;

    protected static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>An address of the page that keeps the filters, so that coming back finds them.</summary>
    protected string WithFilters(string path)
    {
        var query = string.Join('&', ToQuery(Filters)
            .Where(p => !string.IsNullOrEmpty(p.Value))
            .Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}"));
        return query.Length == 0 ? path : $"{path}?{query}";
    }

    protected string HrefOf(string key) => WithFilters($"{ListPath}/{Uri.EscapeDataString(key)}");

    /// <summary>Starts the list of the current filters over: its first page and its count.</summary>
    protected async Task LoadListAsync()
    {
        var loader = CreateLoader(Filters);
        IReadOnlyList<TItem> first;
        var failed = false;
        _reading = loader;
        try
        {
            first = await loader.GetRangeAsync(0, 1);
        }
        catch
        {
            first = [];
            failed = true;
        }

        // Other filters were chosen meanwhile.
        if (_reading != loader)
            return;

        // The former list stays on screen until the first page of the new one is there.
        Loader = loader;
        LoadFailed = failed;
        SelectableCount = loader.TotalCount;
        _firstKey = first.Count > 0 ? KeyOf(first[0]) : null;
    }

    /// <summary>Reads the list and the sheet again, after a change on the server.</summary>
    protected async Task ReloadAsync()
    {
        await LoadListAsync();
        await LoadDetailAsync(force: true);
    }

    /// <summary>Reads the list again after items are gone. The sheet of one of them leads back to the list.</summary>
    protected async Task ReloadAfterDeleteAsync(IReadOnlyCollection<string> deletedKeys)
    {
        if (Detail is { } detail && deletedKeys.Contains(KeyOf(detail)))
            Detail = null;

        await LoadListAsync();

        if (OpenKey is { } open && deletedKeys.Contains(open))
            Navigation.NavigateTo(WithFilters(ListPath), replace: true);
        else
            await LoadDetailAsync(force: true);
    }

    protected async Task ApplyFiltersAsync(TFilters filters)
    {
        if (Equals(filters, Filters))
            return;

        Filters = filters;
        _selectedKeys.Clear();
        PageFilterUrlSync.SetQuery(Navigation, ToQuery(filters));
        try
        {
            await PageFilterStorage.SaveAsync(FilterStorageKey, ToRemember(filters), FilterTypeInfo, CancellationToken.None);
        }
        catch
        {
            // A full or private-mode storage must not break the page.
        }

        await LoadListAsync();
        await LoadDetailAsync();
    }

    protected Task ResetFiltersAsync()
    {
        _searchDelay?.Cancel();
        SearchText = "";
        return ApplyFiltersAsync(ClearFilters(Filters));
    }

    protected async Task OnSearchChangedAsync(string? value)
    {
        SearchText = value ?? "";
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        var delay = _searchDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(SearchDelayMs, delay.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ApplyFiltersAsync(WithSearch(Filters, NullIfBlank(SearchText.Trim())));
    }

    protected void EnterSelectionMode()
    {
        SelectionMode = true;
        _selectedKeys.Clear();
        _selectionKeys ??= new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSelectionSelectAllAsync));
        _ = _selectionKeys.SetEnabledAsync(true);
    }

    protected void ExitSelectionMode()
    {
        if (!SelectionMode)
            return;

        SelectionMode = false;
        _selectedKeys.Clear();
        _ = _selectionKeys?.SetEnabledAsync(false);
    }

    protected bool IsSelected(TItem item) => _selectedKeys.Contains(KeyOf(item));

    protected void ToggleSelection(TItem item)
    {
        var key = KeyOf(item);
        if (!_selectedKeys.Remove(key) && CanSelect(item))
            _selectedKeys.Add(key);
    }

    /// <summary>What a click on a line does while selecting. Otherwise the line follows its link.</summary>
    protected EventCallback OnRowClick(TItem item) =>
        SelectionMode ? EventCallback.Factory.Create(this, () => ToggleSelection(item)) : default;

    protected async Task ToggleSelectAllAsync()
    {
        if (AllSelected)
            _selectedKeys.Clear();
        else
            await SelectAllAsync();
    }

    private async Task<TFilters?> LoadRememberedFiltersAsync()
    {
        try
        {
            return await PageFilterStorage.LoadAsync(FilterStorageKey, FilterTypeInfo, CancellationToken.None);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Reads the item of the address, else the first of the list.</summary>
    private async Task LoadDetailAsync(bool force = false)
    {
        if (CurrentKey is not { } key)
        {
            await SetDetailAsync(null);
            DetailMissing = false;
            return;
        }

        if (!force && Detail is { } shown && KeyOf(shown) == key)
        {
            DetailMissing = false;
            return;
        }

        // The sheet stays on screen while the same item is read again.
        if (Detail is { } other && KeyOf(other) != key)
            await SetDetailAsync(null);
        DetailMissing = false;

        var item = ListItemsArePartial ? null : Loader?.Find(key);
        if (item is null)
        {
            try
            {
                item = await ReadItemAsync(key);
            }
            catch
            {
                item = null;
            }
        }

        // Another item was opened meanwhile.
        if (CurrentKey != key)
            return;

        await SetDetailAsync(item);
        DetailMissing = item is null;
    }

    private async Task SetDetailAsync(TItem? item)
    {
        if (ReferenceEquals(Detail, item))
            return;

        Detail = item;
        await OnDetailChangedAsync(item);
    }

    /// <summary>Selects every result of the filters, also the ones the list has not read yet.</summary>
    private async Task SelectAllAsync()
    {
        if (Loader is not { } loader || Selecting)
            return;

        Selecting = true;
        try
        {
            var items = await loader.GetAllAsync();
            if (Loader != loader || !SelectionMode)
                return;

            _selectedKeys.Clear();
            _selectedKeys.UnionWith(items.Where(CanSelect).Select(KeyOf));
            SelectableCount = _selectedKeys.Count;
        }
        catch (Exception ex)
        {
            OnSelectionFailed(ex);
        }
        finally
        {
            Selecting = false;
        }
    }

    private void OnSelectionEscape()
    {
        if (SelectionBusy)
            return;

        ExitSelectionMode();
        StateHasChanged();
    }

    private async Task OnSelectionSelectAllAsync()
    {
        if (!SelectionMode || SelectionBusy)
            return;

        await SelectAllAsync();
        StateHasChanged();
    }
}
