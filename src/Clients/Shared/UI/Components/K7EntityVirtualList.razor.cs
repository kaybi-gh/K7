using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Long list of <see cref="K7EntityRow"/> read as it scrolls, for the index of a
/// <see cref="K7SettingsSplit"/>. To show another query, give the component another <c>@key</c>.
/// </summary>
public partial class K7EntityVirtualList<TItem>
{
    private Virtualize<TItem>? _virtualize;

    [Parameter, EditorRequired] public ItemsProviderDelegate<TItem> ItemsProvider { get; set; } = default!;
    [Parameter, EditorRequired] public RenderFragment<TItem> ItemTemplate { get; set; } = default!;

    /// <summary>What tells an item apart from the others, its id for instance.</summary>
    [Parameter, EditorRequired] public Func<TItem, object> ItemKey { get; set; } = default!;

    /// <summary>Tells the same item apart from a new one when a range is read again. Compare by id.</summary>
    [Parameter] public IEqualityComparer<TItem> ItemComparer { get; set; } = EqualityComparer<TItem>.Default;

    /// <summary>Height of a line with its gap, in pixels.</summary>
    [Parameter] public float RowHeight { get; set; } = 64;

    [Parameter] public int OverscanCount { get; set; } = 10;

    /// <summary>Reads the lines on screen again, and stays where the page is.</summary>
    public async Task RefreshAsync()
    {
        if (_virtualize is null)
            return;

        await _virtualize.RefreshDataAsync();
        StateHasChanged();
    }

    /// <summary>Scrolls the page to the item at this index, whether it was read or not.</summary>
    public async Task ScrollToItemAsync(int index)
    {
        if (_virtualize is not null)
            await _virtualize.ScrollToItemAsync(index);
    }
}
