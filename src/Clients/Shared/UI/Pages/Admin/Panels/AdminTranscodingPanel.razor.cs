using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminTranscodingPanel
{
    private TranscodeSettingsDto? _settings;
    private FfmpegCapabilitiesDto? _capabilities;
    private FfmpegTranscodeTestResultDto? _testResult;
    private bool _loading = true;
    private bool _saving;
    private bool _testing;

    private readonly SettingsFormTracker<TranscodeSettingsDto> _formTracker = new();

    private bool IsDirty => _settings is not null && _formTracker.IsDirty(_settings);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _settings = await TranscodeAdmin.GetSettingsAsync();
            _capabilities = await TranscodeAdmin.GetCapabilitiesAsync();
        }
        catch
        {
            _settings = new TranscodeSettingsDto();
        }

        _formTracker.Capture(_settings);
        _loading = false;
    }

    private void CancelChanges() => _settings = _formTracker.Restore();

    private void OnEncoderModeChanged(HardwareEncoderMode mode)
    {
        if (_settings is null)
            return;

        _settings = _settings with { EncoderMode = mode };
    }

    private async Task SaveAsync()
    {
        if (_settings is null || _saving || !IsDirty)
            return;

        _saving = true;
        var snapshot = _formTracker.Snapshot(_settings);

        try
        {
            await TranscodeAdmin.UpdateSettingsAsync(_settings);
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

    private async Task TestEncoderAsync()
    {
        _testing = true;
        _testResult = null;

        try
        {
            _testResult = await TranscodeAdmin.TestEncoderAsync();
            if (_testResult.Capabilities is not null)
                _capabilities = _testResult.Capabilities;
        }
        catch (Exception ex)
        {
            _testResult = new FfmpegTranscodeTestResultDto { Success = false, Error = ex.Message };
        }

        _testing = false;
    }
}
