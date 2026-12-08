using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The watchlist and the Discover page on one form. It saves the same settings as the
/// settings of the requests and the services page, and only overwrites its own fields.
/// </summary>
public partial class AdminDiscoveryPanel
{
    public const string BasePath = "/admin/discovery";

    private readonly SettingsFormTracker<DiscoverySettingsDto> _formTracker = new();
    private DiscoverySettingsDto? _settings;
    private bool _loading = true;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>
    /// The group of an older address of the page, which had groups. The ones that moved to the
    /// settings of the requests lead there; the others show the page.
    /// </summary>
    [Parameter] public string? Section { get; set; }

    private bool IsDirty => _settings is not null && _formTracker.IsDirty(_settings);

    /// <summary>Where an older address of this page leads now. Null when it shows this page.</summary>
    public static string? MovedTo(string? section) => section?.ToLowerInvariant() switch
    {
        AdminRequestSettingsPanel.QuotasSection
            or AdminRequestSettingsPanel.MoviesSection
            or AdminRequestSettingsPanel.SeriesSection
            or AdminRequestSettingsPanel.MusicSection => AdminRequestSettingsPanel.SectionHref(section.ToLowerInvariant()),
        null or "" => null,
        _ => BasePath
    };

    protected override void OnParametersSet()
    {
        // The page had groups once: their addresses still lead somewhere.
        if (MovedTo(Section) is { } target)
            Navigation.NavigateTo(target, replace: true);
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private string CacheLabel(int hours) => hours switch
    {
        1 => L["CatalogCacheHour"],
        < 24 => string.Format(L["CatalogCacheHours"], hours),
        24 => L["CatalogCacheDay"],
        _ => string.Format(L["CatalogCacheDays"], hours / 24)
    };

    private async Task LoadAsync()
    {
        _loading = true;
        try
        {
            _settings = await Discovery.GetDiscoverySettingsAsync();
            _formTracker.Capture(_settings);
        }
        catch (Exception ex)
        {
            // No fallback to default values: saving them would overwrite the real settings.
            _settings = null;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    private void Update(Func<DiscoverySettingsDto, DiscoverySettingsDto> update)
    {
        if (_settings is null)
            return;

        _settings = update(_settings);
    }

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
        if (_settings is null)
            return;

        _settings = _formTracker.Restore();
    }

    /// <summary>
    /// The fields of this page, laid over <paramref name="latest"/>: the requests and the
    /// services are edited on their own pages, and what was saved there meanwhile is kept.
    /// </summary>
    public static DiscoverySettingsDto Merge(DiscoverySettingsDto latest, DiscoverySettingsDto edited) =>
        latest with
        {
            WatchlistEnabled = edited.WatchlistEnabled,
            DiscoverEnabled = edited.DiscoverEnabled,
            MovieDiscoverEnabled = edited.MovieDiscoverEnabled,
            SerieDiscoverEnabled = edited.SerieDiscoverEnabled,
            MusicDiscoverEnabled = edited.MusicDiscoverEnabled,
            CatalogCacheHours = edited.CatalogCacheHours,
            MusicPreviewsEnabled = edited.MusicPreviewsEnabled
        };

    private async Task SaveAsync()
    {
        if (_settings is null || _saving || !IsDirty)
            return;

        _saving = true;
        try
        {
            var latest = await Discovery.GetDiscoverySettingsAsync();
            var saved = Merge(latest, _settings);
            await Discovery.UpdateDiscoverySettingsAsync(saved);
            _settings = saved;
            _formTracker.Capture(saved);
            Snackbar.Add(L["SaveSuccess"], K7Severity.Success);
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
