using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

/// <summary>
/// Every playback setting the account chose for itself, next to the value of the server, with a
/// way to follow the server again for one of them or for all.
/// </summary>
public partial class SettingsDifferencesPage
{
    private List<SettingOverrideDto>? _choices;
    private bool _loading = true;
    private bool _saving;

    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private AudioPlayerSettingsApplier SettingsApplier { get; set; } = default!;
    [Inject] private MusicSessionPersistenceService MusicSessions { get; set; } = default!;
    [Inject] private IPlayerService PlayerService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            await LoadAsync();
        }
        catch (HttpRequestException)
        {
            _choices = null;
        }

        _loading = false;
    }

    private async Task LoadAsync() => _choices = await UserPreferencesService.GetSettingOverridesAsync();

    private async Task ConfirmFollowAllAsync()
    {
        if (_choices is not { Count: > 0 } choices)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["FollowAll"],
            L["FollowAllMessage"],
            yesText: L["FollowAll"],
            cancelText: S["Cancel"]);

        if (confirmed is true)
            await FollowAsync(choices);
    }

    private async Task FollowAsync(IReadOnlyCollection<SettingOverrideDto> choices)
    {
        if (_saving)
            return;

        _saving = true;
        try
        {
            await UserPreferencesService.FollowServerAsync(choices);
            await ApplyAsync(choices);
            await LoadAsync();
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

    /// <summary>The players of this device take the values that replace the choices.</summary>
    private async Task ApplyAsync(IReadOnlyCollection<SettingOverrideDto> choices)
    {
        if (choices.Any(choice => choice.Section == InheritedSettingsSectionNames.AudioPlayer))
        {
            var settings = await UserPreferencesService.GetEffectiveAudioPlayerSettingsAsync();
            SettingsApplier.Apply(settings);
            await MusicSessions.ApplyRememberSettingAsync(settings.RememberMusicSession != false);
        }

        if (choices.Any(choice => choice.Section == InheritedSettingsSectionNames.VideoPlayer))
            PlayerService.ApplyVideoPlayerUxSettings(await UserPreferencesService.GetEffectiveVideoPlayerSettingsAsync());
    }
}
