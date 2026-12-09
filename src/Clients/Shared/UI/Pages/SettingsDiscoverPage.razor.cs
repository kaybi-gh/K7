using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Constants;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

/// <summary>
/// The rows of the Discover page of the account, one tab at a time among the kinds the server
/// suggests to it. An account that never changed anything follows the default of the server;
/// its first change gives it a choice of its own, and "reset to defaults" goes back to following
/// the server (every tab). Changes save on their own.
/// </summary>
public partial class SettingsDiscoverPage : IDisposable
{
    private readonly SettingsFormTracker<DiscoveryPreferencesDto> _tracker = new();
    private SettingsAutoSaveSession<DiscoveryPreferencesDto>? _session;
    private DiscoveryPreferencesDto _preferences = DiscoveryPreferencesRules.Normalize(null);
    private IReadOnlyList<MediaType> _kinds = DiscoverKinds.Available(true, true, true);
    private bool _hasOwnChoice;
    private bool _enabled;
    private bool _loaded;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private SettingsSaveState SaveState => _session?.State ?? SettingsSaveState.Idle;

    private bool IsBusy => _session?.IsBusy ?? false;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            // A page the account does not have has no rows to choose, nor a kind the server
            // does not suggest to it.
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync();
            _enabled = availability.DiscoverEnabled;
            _kinds = DiscoverKinds.Available(
                availability.MovieDiscoverEnabled, availability.SerieDiscoverEnabled, availability.MusicDiscoverEnabled);
            if (!_enabled)
            {
                _loaded = true;
                return;
            }

            _preferences = await DiscoveryService.GetDiscoveryPreferencesAsync();
            _hasOwnChoice = await PreferencesService.UserSettingExistsAsync(UserPreferenceKeys.DiscoveryPreferences);
        }
        catch (HttpRequestException)
        {
            // Offline: edit the built-in rows, the save will report the failure.
            _enabled = true;
        }

        _tracker.Capture(_preferences);
        _session = new SettingsAutoSaveSession<DiscoveryPreferencesDto>(
            _tracker,
            () => _loaded ? _preferences : null,
            SaveAsync,
            InvokeAsync,
            StateHasChanged,
            ex => Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error));
        _loaded = true;
    }

    protected override void OnAfterRender(bool firstRender) => _session?.OnAfterRender();

    public void Dispose() => _session?.Dispose();

    private async Task SaveAsync()
    {
        await DiscoveryService.UpdateDiscoveryPreferencesAsync(_preferences);
        _hasOwnChoice = true;
    }

    // From the first change on, the account keeps its own rows. The session saves after the
    // render this event brings.
    private void OnRowsChanged() => _hasOwnChoice = true;

    private async Task ResetAsync()
    {
        if (_session is null)
            return;

        await _session.RunAsync(async () =>
        {
            await DiscoveryService.ResetDiscoveryPreferencesAsync();
            _preferences = await DiscoveryService.GetDiscoveryPreferencesAsync();
            _hasOwnChoice = false;
            _tracker.Capture(_preferences);
        });
    }
}
