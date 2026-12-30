using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminMusicIntelligencePanel
{
    private MusicIntelligenceSettingsDto? _settings;
    private bool _loading = true;
    private bool _saving;
    private bool _testing;
    private MusicIntelligenceConnectionResultDto? _testResult;

    private readonly SettingsFormTracker<MusicIntelligenceSettingsDto> _formTracker = new();

    private bool IsDirty => _settings is not null && _formTracker.IsDirty(_settings);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _settings = await MusicIntelligenceAdmin.GetSettingsAsync();
        }
        catch
        {
            _settings = new MusicIntelligenceSettingsDto();
        }

        _formTracker.Capture(_settings);
        _loading = false;
    }

    private void CancelChanges() => _settings = _formTracker.Restore();

    private void OnEnabledChanged(bool enabled)
    {
        if (_settings is null)
            return;

        _settings = _settings with { Enabled = enabled };
        _testResult = null;
    }

    private void OnInstantPlaylistEnabledChanged(bool enabled)
    {
        if (_settings is null)
            return;

        _settings = _settings with { InstantPlaylistEnabled = enabled };
    }

    private void OnAutoAnalysisEnabledChanged(bool enabled)
    {
        if (_settings is null)
            return;

        _settings = _settings with { AutoAnalysisEnabled = enabled };
    }

    private void OnAutoAnalysisDelayChanged(int minutes)
    {
        if (_settings is null)
            return;

        _settings = _settings with
        {
            AutoAnalysisDelayMinutes = Math.Clamp(minutes, 1, MusicIntelligenceSettingsDto.MaxAutoAnalysisDelayMinutes)
        };
    }

    private void OnFullAnalysisIntervalChanged(int days)
    {
        if (_settings is null)
            return;

        _settings = _settings with
        {
            FullAnalysisIntervalDays = Math.Clamp(days, 0, MusicIntelligenceSettingsDto.MaxFullAnalysisIntervalDays)
        };
    }

    private async Task SaveAsync()
    {
        if (_settings is null || _saving || !IsDirty)
            return;

        _saving = true;
        var snapshot = _formTracker.Snapshot(_settings);

        try
        {
            await MusicIntelligenceAdmin.UpdateSettingsAsync(_settings);
            _formTracker.CaptureSnapshot(snapshot);
            Snackbar.Add(L["SaveSuccess"], K7Severity.Success);
        }
        catch
        {
            Snackbar.Add(L["SaveError"], K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }

    private async Task TestConnection()
    {
        if (_settings is null)
            return;

        _testing = true;
        _testResult = null;

        try
        {
            _testResult = await MusicIntelligenceAdmin.TestConnectionAsync(_settings);
        }
        catch (Exception ex)
        {
            _testResult = new MusicIntelligenceConnectionResultDto { Success = false, Error = ex.Message };
        }

        _testing = false;
    }
}
