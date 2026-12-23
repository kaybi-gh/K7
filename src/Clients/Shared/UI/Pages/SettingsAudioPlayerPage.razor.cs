using System.Diagnostics.CodeAnalysis;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsAudioPlayerPage : IDisposable
{
    internal sealed record AudioFormState(
        AudioPlayerSettingsDto Settings,
        AudioPlaybackPolicySettingsDto Policy);

    private const string BasePath = "/settings/audio-player";

    private AudioPlayerSettingsDto? _settings;

    /// <summary>What the account gets from the server, without the sound this device chose.</summary>
    private AudioPlayerSettingsDto _accountSettings = new();

    private AudioPlaybackPolicySettingsDto? _audioPolicy;
    private bool _loading = true;
    private bool _saving;
    private bool _hasUserOverride;
    private SettingOverrides? _overrides;
    private readonly SettingsFormTracker<AudioFormState> _formTracker = new();
    private readonly SettingsAutoSave _autoSave = new();
    private SettingsSaveState _saveStatus;
    private bool _disposed;

    /// <summary>Sub-page to show. Null shows the index (plus the first sub-page on wide screens).</summary>
    [Parameter] public string? Section { get; set; }

    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private AudioPlayerSettingsApplier SettingsApplier { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private MusicSessionPersistenceService MusicSessions { get; set; } = default!;

    private IReadOnlyList<SettingsSection> Sections => AudioSettingsSections.Build(L);

    private bool IsSectionOpen => Sections.Any(s => s.Key == AudioSettingsSections.Resolve(Section));

    private string ActiveSection => IsSectionOpen ? AudioSettingsSections.Resolve(Section)! : AudioSettingsSections.Sound;

    private IReadOnlyList<SettingsGroup> Groups =>
        AudioSettingsSections.Groups(Sections.First(s => s.Key == ActiveSection), L);

    private string ActiveSectionTitle => Sections.First(s => s.Key == ActiveSection).Title;

    /// <summary>
    /// Edits waiting for the debounce already count as saving, so the indicator stays visible
    /// from the change to the end of the request instead of flashing.
    /// </summary>
    private SettingsSaveState CurrentSaveState =>
        _saveStatus != SettingsSaveState.Failed && IsDirty ? SettingsSaveState.Saving : _saveStatus;

    private bool IsDirty =>
        _settings is not null
        && _audioPolicy is not null
        && _formTracker.IsDirty(new AudioFormState(_settings, _audioPolicy));

    private bool ResetDisabled => !IsDirty && !_hasUserOverride;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _autoSave.Dispose();

        // Leaving inside the quiet time: send the last change instead of dropping it.
        if (!_saving && IsDirty)
            PersistAsync().FireAndForget();
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            ShowAccountSettings(await UserPreferencesService.GetEffectiveAudioPlayerSettingsAsync());
            _audioPolicy = await UserPreferencesService.GetEffectiveAudioPlaybackPolicySettingsAsync();
            SettingsApplier.Apply(_settings);
            CaptureFormState();
            await RefreshOverrideStateAsync();
        }
        catch
        {
            ShowAccountSettings(new AudioPlayerSettingsDto());
            _audioPolicy = new AudioPlaybackPolicySettingsDto();
            CaptureFormState();
            await RefreshOverrideStateAsync();
        }

        _loading = false;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (_loading || _saving || _disposed || _settings is null || _audioPolicy is null)
            return;

        var state = new AudioFormState(_settings, _audioPolicy);
        if (!_formTracker.IsDirty(state))
            return;

        _autoSave.Schedule(_formTracker.Snapshot(state), () => InvokeAsync(SaveAsync));
    }

    private void OnSettingsChanged(AudioPlayerSettingsDto value)
    {
        // Kept on the device at once: the account never gets these.
        var sound = DeviceSoundSettings.Read(DeviceStorage);
        sound.WithChanges(sound.Over(_accountSettings), value).Write(DeviceStorage);

        _settings = value;
        SettingsApplier.Apply(_settings);
    }

    [MemberNotNull(nameof(_settings))]
    private void ShowAccountSettings(AudioPlayerSettingsDto account)
    {
        _accountSettings = account;
        _settings = DeviceSoundSettings.Read(DeviceStorage).Over(account);
    }

    private void OnAudioPolicyChanged(AudioPlaybackPolicySettingsDto value)
    {
        _audioPolicy = value;
    }

    private void CaptureFormState()
    {
        if (_settings is null || _audioPolicy is null)
            return;

        _formTracker.Capture(new AudioFormState(_settings, _audioPolicy));
    }

    private async Task SaveAsync()
    {
        if (_saving || _settings is null || _audioPolicy is null)
            return;

        _autoSave.Cancel();
        _saving = true;
        _saveStatus = SettingsSaveState.Saving;
        StateHasChanged();
        try
        {
            // Snapshot what is sent: edits made while the request is in flight stay dirty
            // and trigger the next save.
            var sentSnapshot = _formTracker.Snapshot(new AudioFormState(_settings, _audioPolicy));
            var rememberSession = _settings.RememberMusicSession != false;
            await PersistAsync();
            await MusicSessions.ApplyRememberSettingAsync(rememberSession);
            _formTracker.CaptureSnapshot(sentSnapshot);
            _autoSave.Reset();
            await RefreshOverrideStateAsync();
            _saveStatus = SettingsSaveState.Saved;
        }
        catch (Exception ex)
        {
            _saveStatus = SettingsSaveState.Failed;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
            if (!_disposed)
                StateHasChanged();
        }
    }

    private async Task PersistAsync()
    {
        if (_settings is null || _audioPolicy is null)
            return;

        var saved = _formTracker.Restore();
        await Task.WhenAll(
            UserPreferencesService.SaveAudioPlayerSettingsAsync(
                DeviceSoundSettings.WithSoundOf(_accountSettings, saved.Settings),
                DeviceSoundSettings.WithSoundOf(_accountSettings, _settings)),
            UserPreferencesService.SaveAudioPlaybackPolicyAsync(saved.Policy, _audioPolicy));
    }

    private async Task ConfirmResetAsync()
    {
        if (_saving)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            S["ResetToDefaultsTitle"],
            S["ResetToDefaultsMessage"],
            yesText: S["ResetToDefaults"],
            cancelText: S["Cancel"]);

        if (confirmed is true)
            await ResetAsync();
    }

    private async Task ResetAsync()
    {
        if (_saving)
            return;

        _autoSave.Reset();
        _saveStatus = SettingsSaveState.Idle;
        _saving = true;
        try
        {
            await Task.WhenAll(
                UserPreferencesService.ResetUserAudioPlayerSettingsAsync(),
                UserPreferencesService.ResetUserAudioPlaybackPolicySettingsAsync());
            new DeviceSoundSettings().Write(DeviceStorage);
            await ReloadInheritedSettingsAsync();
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

    private async Task RefreshOverrideStateAsync()
    {
        _overrides = await SettingOverrides.LoadAsync(UserPreferencesService, FollowServerAsync);

        // A server that cannot list the choices of the account says nothing about this device.
        var sound = DeviceSoundSettings.Read(DeviceStorage);
        if (sound.Choices.Count > 0)
            _overrides = (_overrides ?? new SettingOverrides([], FollowServerAsync)).WithDevice(sound, _accountSettings);

        _hasUserOverride = _overrides?.HasAny(
                InheritedSettingsSectionNames.AudioPlayer,
                InheritedSettingsSectionNames.AudioPlaybackPolicy)
            ?? await UserPreferenceOverrideHelper.HasAudioOverridesAsync(UserPreferencesService);
    }

    private async Task ReloadInheritedSettingsAsync()
    {
        ShowAccountSettings(await UserPreferencesService.GetEffectiveAudioPlayerSettingsAsync());
        _audioPolicy = await UserPreferencesService.GetEffectiveAudioPlaybackPolicySettingsAsync();
        SettingsApplier.Apply(_settings);
        await MusicSessions.ApplyRememberSettingAsync(_settings.RememberMusicSession != false);
        CaptureFormState();
        await RefreshOverrideStateAsync();
    }

    private async Task FollowServerAsync(SettingOverrideDto choice)
    {
        // The form is read again below: what was just edited goes first.
        if (IsDirty)
            await SaveAsync();

        if (_saving || IsDirty)
            return;

        _saving = true;
        _saveStatus = SettingsSaveState.Saving;
        try
        {
            await UserPreferencesService.FollowServerAsync([choice]);
            if (choice.Section == InheritedSettingsSectionNames.AudioPlayer)
                DeviceSoundSettings.Read(DeviceStorage).Without(choice.Name).Write(DeviceStorage);

            await ReloadInheritedSettingsAsync();
            _saveStatus = SettingsSaveState.Saved;
        }
        catch (Exception ex)
        {
            _saveStatus = SettingsSaveState.Failed;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
            if (!_disposed)
                StateHasChanged();
        }
    }
}
