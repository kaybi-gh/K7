using K7.Clients.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Index of a <see cref="K7SettingsSplit"/> fed by a <see cref="PagedListLoader{TItem}"/>: reads on as the
/// page scrolls, and says when nothing matches or when the server failed.
/// </summary>
public partial class K7PagedEntityList<TItem>
{
    private K7EntityVirtualList<TItem>? _list;
    private PagedListLoader<TItem>? _shown;
    private object? _shownQuery;
    private IEqualityComparer<TItem> _sameItem = EqualityComparer<TItem>.Default;
    private bool _failed;

    /// <summary>What the list shows. Another instance reads its lines again.</summary>
    [Parameter, EditorRequired] public PagedListLoader<TItem>? Loader { get; set; }

    /// <summary>
    /// The filters behind <see cref="Loader"/>. Others start the list from its top. The same ones, after a
    /// change on the server, keep its place.
    /// </summary>
    [Parameter] public object? Query { get; set; }

    /// <summary>What tells an item apart from the others, as given to the loader.</summary>
    [Parameter, EditorRequired] public Func<TItem, string> KeyOf { get; set; } = default!;

    [Parameter, EditorRequired] public RenderFragment<TItem> ItemTemplate { get; set; } = default!;

    [Parameter] public string EmptyText { get; set; } = "";

    /// <summary>The first page could not be read.</summary>
    [Parameter] public bool LoadFailed { get; set; }

    [Parameter] public EventCallback OnRetry { get; set; }

    /// <summary>Start of the <c>data-testid</c> of the messages.</summary>
    [Parameter] public string TestId { get; set; } = "list";

    /// <summary>The list is on screen, so <see cref="ScrollToItemAsync"/> has something to scroll.</summary>
    public bool IsListShown => _list is not null;

    /// <summary>Scrolls the page to the item at this index, whether it was read or not.</summary>
    public Task ScrollToItemAsync(int index) => _list?.ScrollToItemAsync(index) ?? Task.CompletedTask;

    protected override void OnInitialized() =>
        _sameItem = EqualityComparer<TItem>.Create(
            (a, b) => a is null ? b is null : b is not null && KeyOf(a) == KeyOf(b),
            item => KeyOf(item).GetHashCode(StringComparison.Ordinal));

    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(_shown, Loader))
            return;

        var refresh = _shown is not null && Equals(_shownQuery, Query);
        _shown = Loader;
        _shownQuery = Query;
        _failed = false;
        if (refresh && _list is not null)
            await _list.RefreshAsync();
    }

    private async ValueTask<ItemsProviderResult<TItem>> ProvideAsync(ItemsProviderRequest request)
    {
        if (Loader is not { } loader)
            return new ItemsProviderResult<TItem>([], 0);

        try
        {
            var items = await loader.GetRangeAsync(request.StartIndex, request.Count);
            return new ItemsProviderResult<TItem>(items, loader.TotalCount);
        }
        catch
        {
            if (Loader == loader)
            {
                _failed = true;
                await InvokeAsync(StateHasChanged);
            }

            return new ItemsProviderResult<TItem>([], loader.TotalCount);
        }
    }

    private async Task RetryAsync()
    {
        _failed = false;
        await OnRetry.InvokeAsync();
    }
}
