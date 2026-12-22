using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>Search over the settings pages. Closes with the address to open.</summary>
public partial class SettingsSearchDialog
{
    // On TV, OK opens and closes the keyboard: the results are reached with the arrows.
    private bool _isTv;
    private string _query = "";
    private SettingsSearchAudience _audience = new(IsGuest: true);
    private SettingsSearch? _search;
    private IReadOnlyList<SettingsSearchResult> _results = [];
    private int _active;
    private bool _activeMoved;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    /// <summary>Opened from the administration: the pages of the server come first.</summary>
    [Parameter] public bool ServerFirst { get; set; }

    // The focus stays in the field while the arrows move over the results. On TV the results take
    // the focus themselves: nothing else to mark.
    private int ActiveIndex => _isTv ? -1 : _active;

    private string? ActiveId => _results.Count > 0 && !_isTv ? ResultId(_active) : null;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_activeMoved)
            return;

        _activeMoved = false;
        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/K7.Clients.Shared.UI/js/settingsSearch.js");
            await module.InvokeVoidAsync("showResult", ResultId(_active));
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _isTv = await DeviceService.GetDeviceTypeAsync() == DeviceType.TV;
        var isGuest = true;
        var isAdmin = false;
        try
        {
            isGuest = (await UserService.GetCurrentUserAsync())?.IsGuest ?? true;
            isAdmin = await FeatureAccess.HasCapabilityAsync(Capability.CanAccessAdmin);
        }
        catch (Exception)
        {
            // Best effort: only the pages every account can open.
        }

        _audience = new SettingsSearchAudience(isGuest, isAdmin, DeviceService.GetClientType() == ClientType.Native, ServerFirst);
        _search = new SettingsSearch(Localizers, _audience);
        _results = _search.Find(_query);
    }

    private void Search(string? query)
    {
        _query = query ?? "";
        _results = _search?.Find(_query) ?? [];
        _active = 0;
    }

    private void OnKeyDown(KeyboardEventArgs e)
    {
        if (_results.Count == 0)
            return;

        switch (e.Key)
        {
            case "Enter":
                Open(_results[_active]);
                break;
            case "ArrowDown" when !_isTv:
                Move(1);
                break;
            case "ArrowUp" when !_isTv:
                Move(-1);
                break;
        }
    }

    private void Move(int step)
    {
        _active = (_active + step + _results.Count) % _results.Count;
        _activeMoved = true;
    }

    private static string ResultId(int index) => $"settings-search-result-{index}";

    private void Open(SettingsSearchResult result) => Dialog.Close(K7DialogResult.Ok(result.Href));
}
