using K7.Clients.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class K7Menu : IAsyncDisposable
{
    /// <summary>Name of the value the buttons of the activator read: whether the menu they open is open.</summary>
    internal const string OpenCascade = "K7MenuOpen";

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired] public RenderFragment ActivatorContent { get; set; } = default!;
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string Class { get; set; } = "";
    [Parameter] public string? Title { get; set; }

    /// <summary>Second line of the header, under <see cref="Title"/>: what the menu acts on.</summary>
    [Parameter] public string? Subtitle { get; set; }

    /// <summary>Icon buttons at the end of the header (<see cref="K7MenuAction"/>). The focus still starts on the first line.</summary>
    [Parameter] public RenderFragment? HeaderActions { get; set; }
    [Parameter] public bool Disabled { get; set; }

    /// <summary>
    /// Renders the content only while the menu is open. Required in the lines of a virtualized
    /// list: Virtualize measures them with a DOM range, which counts the text of closed menus.
    /// </summary>
    [Parameter] public bool Lazy { get; set; }
    [Parameter] public bool Open { get; set; }
    [Parameter] public EventCallback<bool> OpenChanged { get; set; }
    [Parameter] public ElementReference PositionAnchor { get; set; }
    [Parameter] public bool HasPositionAnchor { get; set; }

    private bool _open;
    private bool _layerPushed;
    private bool _dropdownChromeReady;
    private bool _dropdownPlaced;
    private bool _placementPending;
    private bool _mobileMenuAttached;
    private bool _openParameterSeen;
    private bool _lastOpenParameter;
    private ElementReference _root;
    private ElementReference _dropdown;
    private ElementReference _backdrop;
    private DotNetObjectReference<LayerCloseCallback>? _closeCallbackRef;

    /// <summary>The menu closed: its submenus go back to their line.</summary>
    internal event Action? Closed;

    /// <summary>A submenu opened: any other one of this menu closes.</summary>
    internal event Action<K7SubMenu>? SubMenuOpened;

    internal void NotifySubMenuOpened(K7SubMenu subMenu) => SubMenuOpened?.Invoke(subMenu);

    internal void Close() => CloseAsync().FireAndForget();

    private async Task CloseAsync()
    {
        if (!_open) return;
        await CloseMenuInternalAsync();
        _open = false;
        await OpenChanged.InvokeAsync(false);
        StateHasChanged();
    }

    private async Task Toggle()
    {
        if (Disabled)
            return;

        // Closed first: the way out is a picture of the menu, taken before its content goes.
        if (_open)
        {
            await CloseAsync();
            return;
        }

        _open = true;
        await OpenChanged.InvokeAsync(true);
        await OpenMenuInternalAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Disabled && _open)
        {
            await CloseMenuInternalAsync();
            _open = false;
            if (OpenChanged.HasDelegate)
                await OpenChanged.InvokeAsync(false);
        }

        // Controlled (@bind-Open): parent owns Open.
        if (OpenChanged.HasDelegate)
        {
            if (_open == Open)
                return;

            _open = Open && !Disabled;
            if (_open)
                await OpenMenuInternalAsync();
            else
                await CloseMenuInternalAsync();
            return;
        }

        // Uncontrolled: do not treat the default Open=false as "close" on every parent
        // re-render (e.g. remote panel 1 Hz ticks). Only react when Open actually changes.
        if (!_openParameterSeen)
        {
            _openParameterSeen = true;
            _lastOpenParameter = Open;
            if (Open && !_open && !Disabled)
            {
                _open = true;
                await OpenMenuInternalAsync();
            }

            return;
        }

        if (_lastOpenParameter == Open)
            return;

        _lastOpenParameter = Open;
        _open = Open && !Disabled;
        if (_open)
            await OpenMenuInternalAsync();
        else
            await CloseMenuInternalAsync();
    }

    private async Task OpenMenuInternalAsync()
    {
        _closeCallbackRef?.Dispose();
        _closeCallbackRef = DotNetObjectReference.Create(new LayerCloseCallback(Close));
        await InvokeAsync(StateHasChanged);
        try
        {
            await SpatialNav.AttachLayerCallbackAsync(_dropdown, _closeCallbackRef);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_open)
        {
            _layerPushed = false;
            _dropdownChromeReady = false;
            _dropdownPlaced = false;
            _placementPending = false;
            if (_mobileMenuAttached)
            {
                try
                {
                    await DetachMobileMenuAsync();
                }
                catch (Exception ex) when (ex is JSException or InvalidOperationException)
                {
                }
            }

            return;
        }

        // Submenu swaps and parent re-renders (filter apply) must not teleport or
        // re-anchor the panel. Restore --placed after Blazor rewrites the class
        // attribute so a later render cannot hide an already-open menu.
        if (_dropdownChromeReady)
        {
            if (!_dropdownPlaced)
            {
                _dropdownPlaced = true;
                await InvokeAsync(StateHasChanged);
            }

            try
            {
                await JS.InvokeVoidAsync("K7.revealDropdown", _dropdown);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException)
            {
            }

            return;
        }

        // A render during the awaits below (menu content arriving, parent StateHasChanged)
        // ran this placement again: it took --placed off an already shown menu, so the
        // menu blinked once on a long press. One placement at a time.
        if (_placementPending)
            return;

        _placementPending = true;
        try
        {
            // Anchor, portal and position in one call: each interop call is a round trip,
            // about 50 ms apart on a TV box, before the menu can show.
            await JS.InvokeVoidAsync(
                "K7.placeMenuDropdown",
                _root,
                _dropdown,
                _backdrop,
                HasPositionAnchor ? PositionAnchor : null);
            _mobileMenuAttached = true;
            // Positioned: a render from here on keeps --placed in the class attribute.
            _dropdownPlaced = true;

            if (!_layerPushed)
            {
                _layerPushed = true;
                await SpatialNav.PushLayerAsync(_dropdown, "popover", new SpatialNavLayerOptions
                {
                    OnClose = _closeCallbackRef
                });
            }

            _dropdownChromeReady = true;
            _dropdownPlaced = true;
            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            // Element not yet rendered. Retry on the next render.
            _dropdownPlaced = false;
        }
        finally
        {
            _placementPending = false;
        }
    }

    private async Task DetachMobileMenuAsync()
    {
        await JS.InvokeVoidAsync("K7.detachMobileMenu", _root, _dropdown, _backdrop);
        _mobileMenuAttached = false;
    }

    private async Task CloseMenuInternalAsync()
    {
        _layerPushed = false;
        _dropdownChromeReady = false;
        _dropdownPlaced = false;
        _placementPending = false;
        _mobileMenuAttached = false;
        Closed?.Invoke();
        try
        {
            // One call, before the next render: the menu must not be seen losing its content.
            await JS.InvokeVoidAsync("K7.closeMenuDropdown", _root, _dropdown, _backdrop);
            await SpatialNav.PopLayerAsync(_dropdown);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            // Element already removed
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_open)
        {
            try
            {
                if (_mobileMenuAttached)
                    await DetachMobileMenuAsync();
                await SpatialNav.PopLayerAsync(_dropdown);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
        }
        else if (_mobileMenuAttached)
        {
            try
            {
                await DetachMobileMenuAsync();
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
        }

        _closeCallbackRef?.Dispose();
    }
}
