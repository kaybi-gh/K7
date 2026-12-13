using K7.Clients.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.Services;

public sealed class SpatialNavService(IJSRuntime jsRuntime) : ISpatialNavService
{
    public Task PushLayerAsync(ElementReference element, string type, SpatialNavLayerOptions? options = null) =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.pushLayer", element, type, new SpatialNavLayerArgs
        {
            OnClose = options?.OnClose,
            RestoreFocus = options?.RestoreFocus,
            FocusSelector = options?.FocusSelector
        }));

    public Task PopLayerAsync(ElementReference element) =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.popLayer", element));

    public Task AttachLayerCallbackAsync(ElementReference element, object onClose) =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.attachLayerCallback", element, onClose));

    public Task FocusFirstAsync(string? selector = null) =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.focusFirst", selector));

    public Task FocusElementAsync(ElementReference element) =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.focusElement", element));

    public async Task<bool> IsFocusInsideAsync(ElementReference element)
    {
        try
        {
            return await jsRuntime.InvokeAsync<bool>("SpatialNav.isFocusInside", element);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            System.Diagnostics.Debug.WriteLine($"[SpatialNav] IsFocusInside failed: {ex.Message}");
            return false;
        }
    }

    public Task RegisterHomeEscapeAsync<T>(DotNetObjectReference<T> callback, string? homePattern = null) where T : class =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.registerHomeEscape", callback, homePattern));

    public Task RegisterSelectionModeAsync<T>(DotNetObjectReference<T> callback) where T : class =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.registerSelectionMode", callback));

    public Task UnregisterSelectionModeAsync() =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.unregisterSelectionMode"));

    public Task RefreshAsync() =>
        InvokeSafeAsync(() => jsRuntime.InvokeVoidAsync("SpatialNav.refresh"));

    private static async Task InvokeSafeAsync(Func<ValueTask> invoke)
    {
        try
        {
            await invoke();
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            System.Diagnostics.Debug.WriteLine($"[SpatialNav] JS call failed: {ex.Message}");
        }
    }
}

/// <summary>Options object of <c>SpatialNav.pushLayer</c>; JS interop writes the names in camelCase.</summary>
/// <remarks>
/// A class with settable properties, not an anonymous type or a positional record: JS interop
/// serializes by reflection, and under NativeAOT a constructor that takes a struct needs a
/// converter compiled for it.
/// </remarks>
internal sealed class SpatialNavLayerArgs
{
    public object? OnClose { get; init; }

    public ElementReference? RestoreFocus { get; init; }

    public string? FocusSelector { get; init; }
}
