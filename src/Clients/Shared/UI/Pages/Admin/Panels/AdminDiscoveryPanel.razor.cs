using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminDiscoveryPanel
{
    public const string BasePath = "/admin/discovery";
    public const string FeaturesSection = "features";
    public const string QuotasSection = "quotas";
    public const string MoviesSection = "movies";
    public const string SeriesSection = "series";
    public const string MusicSection = "music";

    private readonly SettingsFormTracker<DiscoverySettingsDto> _formTracker = new();
    private DiscoverySettingsDto? _settings;
    private bool _loading = true;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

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

    private void Update(Func<DiscoverySettingsDto, DiscoverySettingsDto> update)
    {
        if (_settings is null)
            return;

        _settings = update(_settings);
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
            var saved = _settings;
            await Discovery.UpdateDiscoverySettingsAsync(saved);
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
