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
/// What the account sees of Discover, then the rows of its page, one tab at a time among the
/// kinds it shows. The page and its kinds (<see cref="DiscoveryVisibilityEditor"/>) are offered
/// while the account may see Discover, among the kinds it may see; they have no default on the
/// server. The rows of an account that never changed them follow the default of the server; its
/// first change gives it rows of its own. "Reset to defaults" forgets both. Changes save on
/// their own.
/// </summary>
public partial class SettingsDiscoverPage : IDisposable
{
    private readonly SettingsFormTracker<DiscoveryPreferencesDto> _tracker = new();
    private SettingsAutoSaveSession<DiscoveryPreferencesDto>? _session;
    private DiscoveryPreferencesDto _preferences = DiscoveryPreferencesRules.Normalize(null);
    private IReadOnlyList<MediaType> _kinds = DiscoverKinds.Available(true, true, true);
    private IReadOnlyList<string> _allowedKinds = MediaRequestRights.Discover;
    private IReadOnlyList<string> _defaultKinds = MediaRequestRights.Discover;
    private DiscoveryVisibilityDto _visibility = new();
    private bool _hasOwnChoice;
    private bool _allowed;
    private bool _savingVisibility;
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
            // A page the account may not see has nothing to choose, nor a kind it is not given.
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync();
            _allowed = availability.DiscoverAllowed;
            _allowedKinds = availability.AllowedDiscoverKinds;
            _defaultKinds = availability.DefaultDiscoverKinds;
            _visibility = availability.Visibility;
            UpdateKinds();
            if (!_allowed)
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
            _allowed = true;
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

    // The tabs of rows are the kinds the account shows.
    private void UpdateKinds()
    {
        IReadOnlyList<string> shown = _visibility.Hidden ? [] : _visibility.Shown(_allowedKinds, _defaultKinds);
        _kinds = DiscoverKinds.Available(
            shown.Contains(MediaRequestRights.MovieDiscover),
            shown.Contains(MediaRequestRights.SerieDiscover),
            shown.Contains(MediaRequestRights.MusicDiscover));
    }

    /// <summary>Saves at once what the account chose to see of Discover; a failure puts the previous choice back.</summary>
    private async Task SetVisibilityAsync(DiscoveryVisibilityDto visibility)
    {
        var previous = _visibility;
        _visibility = visibility;
        UpdateKinds();
        _savingVisibility = true;
        try
        {
            await DiscoveryService.UpdateDiscoveryVisibilityAsync(visibility);
        }
        catch (Exception ex)
        {
            _visibility = previous;
            UpdateKinds();
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _savingVisibility = false;
        }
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
            await DiscoveryService.ResetDiscoveryVisibilityAsync();
            _preferences = await DiscoveryService.GetDiscoveryPreferencesAsync();
            _visibility = new DiscoveryVisibilityDto();
            UpdateKinds();
            _hasOwnChoice = false;
            _tracker.Capture(_preferences);
        });
    }
}
