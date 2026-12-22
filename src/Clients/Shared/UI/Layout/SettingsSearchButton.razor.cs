using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Layout;

/// <summary>
/// Entry of the settings menus that opens the search, also on Ctrl+K. Shows the row an address
/// points at (<c>#setting-...</c>), whoever made the link.
/// </summary>
public partial class SettingsSearchButton : IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<SettingsSearchButton>? _reference;
    private bool _isOpen;
    private string? _shortcut;
    private bool _disposed;

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    /// <summary>The menu of the administration: the pages of the server come first.</summary>
    [Parameter] public bool ServerFirst { get; set; }

    [JSInvokable]
    public Task OnShortcut() => InvokeAsync(OpenAsync);

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Navigation.LocationChanged -= OnLocationChanged;

        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("unlisten");
                await _module.DisposeAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or ObjectDisposedException)
            {
            }
        }

        _reference?.Dispose();
    }

    protected override void OnInitialized() => Navigation.LocationChanged += OnLocationChanged;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        try
        {
            _module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/K7.Clients.Shared.UI/js/settingsSearch.js");
            if (_disposed)
                return;

            _reference = DotNetObjectReference.Create(this);
            _shortcut = await _module.InvokeAsync<string?>("listen", _reference);
            StateHasChanged();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
        }

        await RevealAsync();
    }

    private async Task OpenAsync()
    {
        if (_isOpen)
            return;

        _isOpen = true;
        try
        {
            var parameters = new K7DialogParameters<SettingsSearchDialog> { { x => x.ServerFirst, ServerFirst } };
            var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
            var dialog = await DialogService.ShowAsync<SettingsSearchDialog>(L["Title"], parameters, options);
            var result = await dialog.Result;
            if (result is { Canceled: false, Data: string href })
                Navigation.NavigateTo(href);
        }
        finally
        {
            _isOpen = false;
        }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) =>
        InvokeAsync(RevealAsync).FireAndForget();

    private async Task RevealAsync()
    {
        if (_module is null || SettingIds.TargetOf(Navigation) is not { } anchor)
            return;

        try
        {
            await _module.InvokeVoidAsync("reveal", anchor);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }
}
