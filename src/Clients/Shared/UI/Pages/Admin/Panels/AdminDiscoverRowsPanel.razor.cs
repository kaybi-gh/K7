using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The Discover page of the server on one page: its switches (<see cref="DiscoverySettingsDto"/>:
/// on or off, the kinds it suggests, the cache of the providers, the audio previews), then the
/// rows shown to every account that did not choose its own and which titles they keep. One
/// action bar saves both, like the other server defaults. The switches are the same settings
/// as the request settings and the services page: only the fields of this page are written.
/// </summary>
public partial class AdminDiscoverRowsPanel
{
    public const string BasePath = "/admin/interface/discover";

    private static readonly IReadOnlyList<MediaType> AllKinds = DiscoverKinds.Available(true, true, true);

    private readonly SettingsFormTracker<DiscoveryPreferencesDto> _tracker = new();
    private readonly SettingsFormTracker<DiscoverySettingsDto> _settingsTracker = new();
    private DiscoveryPreferencesDto _preferences = DiscoveryPreferencesRules.Normalize(null);
    private DiscoverySettingsDto? _settings;
    private bool _isLoading = true;
    private bool _saving;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    private bool PreferencesDirty => _tracker.IsDirty(_preferences);

    private bool SettingsDirty => _settings is not null && _settingsTracker.IsDirty(_settings);

    private bool IsDirty => PreferencesDirty || SettingsDirty;

    /// <summary>The kinds the page suggests, as the settings being edited say: the tabs of the rows.</summary>
    private IReadOnlyList<MediaType> Kinds =>
        _settings is { } settings
            ? DiscoverKinds.Available(settings.MovieDiscoverEnabled, settings.SerieDiscoverEnabled, settings.MusicDiscoverEnabled)
            : [];

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            _settings = await DiscoveryService.GetDiscoverySettingsAsync();
            _settingsTracker.Capture(_settings);
        }
        catch (Exception ex)
        {
            // No fallback to default values: saving them would overwrite the real settings.
            _settings = null;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }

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

    private string KindLabel(MediaType kind) => kind switch
    {
        MediaType.Serie => La["KindSeries"],
        MediaType.MusicAlbum => La["KindMusic"],
        _ => La["KindMovies"]
    };

    private string CacheLabel(int hours) => hours switch
    {
        1 => La["CatalogCacheHour"],
        < 24 => string.Format(La["CatalogCacheHours"], hours),
        24 => La["CatalogCacheDay"],
        _ => string.Format(La["CatalogCacheDays"], hours / 24)
    };

    private void Update(Func<DiscoverySettingsDto, DiscoverySettingsDto> update)
    {
        if (_settings is null)
            return;

        _settings = update(_settings);
    }

    // One select for the three switches of the kinds: the settings keep their booleans.
    private void SetKinds(IReadOnlyList<MediaType> kinds) =>
        Update(s => s with
        {
            MovieDiscoverEnabled = kinds.Contains(MediaType.Movie),
            SerieDiscoverEnabled = kinds.Contains(MediaType.Serie),
            MusicDiscoverEnabled = kinds.Contains(MediaType.MusicAlbum)
        });

    private async Task OnBeforeNavigationAsync(LocationChangingContext context)
    {
        if (!IsDirty || _saving)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            S["UnsavedChangesTitle"],
            S["UnsavedChangesMessage"],
            yesText: S["Continue"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            context.PreventNavigation();
    }

    private void CancelChanges()
    {
        _preferences = _tracker.Restore();
        if (_settings is not null)
            _settings = _settingsTracker.Restore();
    }

    /// <summary>
    /// The fields of this page, laid over <paramref name="latest"/>: the requests and the
    /// services are edited on their own pages, and what was saved there meanwhile is kept.
    /// </summary>
    public static DiscoverySettingsDto Merge(DiscoverySettingsDto latest, DiscoverySettingsDto edited) =>
        latest with
        {
            DiscoverEnabled = edited.DiscoverEnabled,
            MovieDiscoverEnabled = edited.MovieDiscoverEnabled,
            SerieDiscoverEnabled = edited.SerieDiscoverEnabled,
            MusicDiscoverEnabled = edited.MusicDiscoverEnabled,
            CatalogCacheHours = edited.CatalogCacheHours,
            MusicPreviewsEnabled = edited.MusicPreviewsEnabled
        };

    private async Task SaveAsync()
    {
        if (_saving || !IsDirty)
            return;

        _saving = true;
        try
        {
            if (SettingsDirty && _settings is not null)
            {
                var latest = await DiscoveryService.GetDiscoverySettingsAsync();
                var saved = Merge(latest, _settings);
                await DiscoveryService.UpdateDiscoverySettingsAsync(saved);
                _settings = saved;
                _settingsTracker.Capture(saved);
            }

            if (PreferencesDirty)
            {
                await DiscoveryService.UpdateDefaultDiscoveryPreferencesAsync(_preferences);
                _tracker.Capture(_preferences);
            }

            Snackbar.Add(La["SaveSuccess"], K7Severity.Success);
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

    // Back to the built-in rows and titles, every tab. The switches of the page are not touched.
    private async Task ResetAsync()
    {
        _saving = true;
        try
        {
            await DiscoveryService.ResetDefaultDiscoveryPreferencesAsync();
            _preferences = DiscoveryPreferencesRules.Normalize(null);
            _tracker.Capture(_preferences);
            Snackbar.Add(L["DefaultReset"], K7Severity.Success);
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
