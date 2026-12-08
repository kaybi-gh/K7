using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminDiscoveryPanel
{
    public const string BasePath = "/admin/discovery";
    public const string FeaturesSection = "features";
    public const string QuotasSection = "quotas";
    public const string MoviesSection = "movies";
    public const string SeriesSection = "series";
    public const string MusicSection = "music";

    // Same bounds as the server.
    private const int MaxQuotaLimit = 1000;
    private const int MaxQuotaDays = 365;

    private readonly SettingsFormTracker<DiscoverySettingsDto> _formTracker = new();
    private DiscoverySettingsDto? _settings;
    private bool _loading = true;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Group of settings from the address. None shows the index, plus the first group on wide screens.</summary>
    [Parameter] public string? Section { get; set; }

    private string CacheLabel(int hours) => hours switch
    {
        1 => L["CatalogCacheHour"],
        < 24 => string.Format(L["CatalogCacheHours"], hours),
        24 => L["CatalogCacheDay"],
        _ => string.Format(L["CatalogCacheDays"], hours / 24)
    };

    /// <summary>The group from the address when it names one, else the first.</summary>
    private string ActiveSection => Section?.ToLowerInvariant() switch
    {
        QuotasSection => QuotasSection,
        MoviesSection => MoviesSection,
        SeriesSection => SeriesSection,
        MusicSection => MusicSection,
        _ => FeaturesSection
    };

    private bool IsSectionOpen => !string.IsNullOrEmpty(Section);

    private bool IsDirty => _settings is not null && _formTracker.IsDirty(_settings);

    protected override Task OnInitializedAsync() => LoadAsync();

    private string GetSectionTitle(string section) => section switch
    {
        QuotasSection => L["QuotasTitle"],
        MoviesSection => L["MoviesTitle"],
        SeriesSection => L["SeriesTitle"],
        MusicSection => L["MusicTitle"],
        _ => L["FeaturesTitle"]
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

    private static int Limit(int value) => Math.Clamp(value, 0, MaxQuotaLimit);

    private static int Days(int value) => Math.Clamp(value, 1, MaxQuotaDays);

    private void Update(Func<DiscoverySettingsDto, DiscoverySettingsDto> update)
    {
        if (_settings is null)
            return;

        _settings = update(_settings);
    }

    /// <summary>The groups of this page share its settings: only leaving the page loses the changes.</summary>
    private bool StaysOnThePage(string targetLocation)
    {
        var path = "/" + Navigation.ToBaseRelativePath(Navigation.ToAbsoluteUri(targetLocation).GetLeftPart(UriPartial.Path)).Trim('/');
        return path.Equals(BasePath, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(BasePath + "/", StringComparison.OrdinalIgnoreCase);
    }

    private async Task OnBeforeNavigationAsync(LocationChangingContext context)
    {
        if (!IsDirty || _saving || StaysOnThePage(context.TargetLocation))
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

    private async Task SaveAsync()
    {
        if (_settings is null || _saving || !IsDirty)
            return;

        _saving = true;
        try
        {
            // The services are edited on their own page: the ones the server has now are kept,
            // so a service added there meanwhile is not removed by this save.
            var latest = await Discovery.GetDiscoverySettingsAsync();
            var saved = _settings with { Services = latest.Services };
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
