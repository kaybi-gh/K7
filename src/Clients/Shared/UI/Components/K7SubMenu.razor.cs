using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A line of a <see cref="K7Menu"/> that opens more lines beside the menu, or in place of it on a
/// phone. The arrow of the panel, Escape and Back return to the line; the menu closes from there.
/// </summary>
public partial class K7SubMenu
{
    private ElementReference _row;
    private ElementReference _panel;
    private bool _open;
    private bool _changePending;
    private bool _openedByKey;

    [Inject] private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter] private K7Menu? ParentMenu { get; set; }

    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter] public string Icon { get; set; } = "";

    /// <summary>What is set today, before the arrow: read without opening the panel.</summary>
    [Parameter] public RenderFragment? Value { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string Class { get; set; } = "";

    protected override void OnInitialized()
    {
        if (ParentMenu is not null)
        {
            ParentMenu.Closed += OnMenuClosed;
            ParentMenu.SubMenuOpened += OnSubMenuOpened;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_changePending)
            return;

        _changePending = false;
        try
        {
            if (_open)
                await JS.InvokeVoidAsync("K7.enterMenuPanel", _panel, _openedByKey);
            else
                await JS.InvokeVoidAsync("K7.leaveMenuPanel", _row);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }
    }

    private void TogglePanel(MouseEventArgs args)
    {
        if (_open)
        {
            HidePanel();
            return;
        }

        _open = true;
        _changePending = true;
        // A key or the remote goes on in the panel. A mouse keeps its line and moves there by itself.
        _openedByKey = args.Detail == 0;
        ParentMenu?.NotifySubMenuOpened(this);
    }

    private void HidePanel()
    {
        _open = false;
        _changePending = true;
    }

    private void OnSubMenuOpened(K7SubMenu opened)
    {
        if (opened == this || !_open)
            return;

        _open = false;
        _changePending = false;
        StateHasChanged();
    }

    // A menu that opens again starts from its first level.
    private void OnMenuClosed()
    {
        _open = false;
        _changePending = false;
    }

    public void Dispose()
    {
        if (ParentMenu is not null)
        {
            ParentMenu.Closed -= OnMenuClosed;
            ParentMenu.SubMenuOpened -= OnSubMenuOpened;
        }
    }
}
