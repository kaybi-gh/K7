using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The default media pages and players of the server, shown to every account that did not set
/// them up. Same settings as the personal ones (<see cref="AppearanceSettingsPanel"/>), for
/// every device or for one type of device. Nothing is saved on change: the defaults reach every
/// account, so they wait for Save, and Cancel drops them.
/// </summary>
public partial class AdminSkinsPanel : IDisposable
{
    private AppearanceSettingsPanel? _panel;
    private bool _saving;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private string ActiveSection => InterfaceSettingsSections.Current(NavigationManager) switch
    {
        InterfaceSettingsSections.AudioPlayer => InterfaceSettingsSections.AudioPlayer,
        InterfaceSettingsSections.VideoPlayer => InterfaceSettingsSections.VideoPlayer,
        _ => InterfaceSettingsSections.MediaPages
    };

    private AppearancePanelSection PanelSection => ActiveSection switch
    {
        InterfaceSettingsSections.AudioPlayer => AppearancePanelSection.AudioPlayer,
        InterfaceSettingsSections.VideoPlayer => AppearancePanelSection.VideoPlayer,
        _ => AppearancePanelSection.MediaPages
    };

    private bool IsDirty => _panel?.IsDirty ?? false;

    /// <summary>Reset only covers the sub-page on screen.</summary>
    private bool ResetDisabled => _panel?.IsOnDefaults ?? true;

    public void Dispose() => NavigationManager.LocationChanged -= OnLocationChanged;

    protected override void OnInitialized() => NavigationManager.LocationChanged += OnLocationChanged;

    // The three sub-pages are the same page: render again when only the address changes.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);

    private void OnPanelStateChanged()
    {
    }

    private async Task SaveAsync()
    {
        if (_saving || !IsDirty)
            return;

        _saving = true;
        try
        {
            // The panel reports its own failures.
            if (_panel is { IsDirty: true })
                await _panel.SaveChangesAsync();

            if (!IsDirty)
                Snackbar.Add(Lg["SaveSuccess"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }

    private void CancelChanges()
    {
        _panel?.CancelChanges();
    }

    /// <summary>Puts the sub-page on screen back on the defaults. Like any change, it waits for Save.</summary>
    private async Task ResetAsync()
    {
        if (_panel is null)
            return;

        await _panel.ResetAsync();
    }
}
