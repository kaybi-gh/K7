using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Options most people never touch, folded at the end of a settings page. The device remembers
/// the choice for every page. A link to one of the settings unfolds them for this visit, and a
/// setting the account changed is counted while it is out of sight.
/// </summary>
public partial class K7AdvancedSettings : IDisposable
{
    private bool _open;

    [CascadingParameter] private SettingOverrides? Overrides { get; set; }

    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>The <c>SettingId</c> of every row inside.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> SettingIds { get; set; } = [];

    [Parameter] public RenderFragment? ChildContent { get; set; }

    private int ChosenCount => Overrides is null ? 0 : SettingIds.Count(id => Overrides.Find(id) is not null);

    private bool IsTargeted =>
        Helpers.SettingIds.TargetOf(Navigation) is { } target
        && SettingIds.Any(id => Helpers.SettingIds.Anchor(id) == target);

    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    protected override void OnInitialized()
    {
        Navigation.LocationChanged += OnLocationChanged;
        _open = DeviceStorage.Get(PreferenceKeys.SHOW_ADVANCED_SETTINGS, false) || IsTargeted;
    }

    private void Toggle()
    {
        _open = !_open;
        DeviceStorage.Set(PreferenceKeys.SHOW_ADVANCED_SETTINGS, _open);
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        if (_open || !IsTargeted)
            return;

        _open = true;
        InvokeAsync(StateHasChanged);
    }
}
