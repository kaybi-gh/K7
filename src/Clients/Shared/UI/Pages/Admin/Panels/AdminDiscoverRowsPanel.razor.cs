using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The rows of the Discover page shown to every account that did not choose its own. Saved with
/// the action bar, like the other server defaults.
/// </summary>
public partial class AdminDiscoverRowsPanel
{
    private readonly SettingsFormTracker<DiscoveryPreferencesDto> _tracker = new();
    private DiscoveryPreferencesDto _preferences = DiscoveryPreferencesRules.Normalize(null);
    private bool _isLoading = true;
    private bool _saving;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private bool IsDirty => _tracker.IsDirty(_preferences);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _preferences = await DiscoveryService.GetDefaultDiscoveryPreferencesAsync();
        }
        catch (HttpRequestException)
        {
            // The built-in rows show, and the save will report the failure.
        }

        _tracker.Capture(_preferences);
        _isLoading = false;
    }

    private void CancelChanges() => _preferences = _tracker.Restore();

    private Task SaveAsync() => PersistAsync(reset: false);

    private Task ResetAsync() => PersistAsync(reset: true);

    private async Task PersistAsync(bool reset)
    {
        _saving = true;
        try
        {
            if (reset)
            {
                await DiscoveryService.ResetDefaultDiscoveryPreferencesAsync();
                _preferences = DiscoveryPreferencesRules.Normalize(null);
            }
            else
            {
                await DiscoveryService.UpdateDefaultDiscoveryPreferencesAsync(_preferences);
            }

            _tracker.Capture(_preferences);
            Snackbar.Add(L[reset ? "DefaultReset" : "DefaultSaved"], K7Severity.Success);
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
}
