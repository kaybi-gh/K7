using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>
/// Every setting the account chose for itself, next to the value of the server, with a
/// way to follow the server again for one of them or for all. Closes with the address of a
/// setting when the user opens one.
/// </summary>
public partial class SettingOverridesDialog
{
    private List<SettingOverrideDto>? _choices;
    private bool _loading = true;
    private bool _saving;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private AudioPlayerSettingsApplier SettingsApplier { get; set; } = default!;
    [Inject] private MusicSessionPersistenceService MusicSessions { get; set; } = default!;
    [Inject] private IPlayerService PlayerService { get; set; } = default!;
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Inject] private ICustomNavStore CustomNavStore { get; set; } = default!;
    [Inject] private IHomeFeedStore HomeFeedStore { get; set; } = default!;
    [Inject] private IServerInfoService ServerInfoService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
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

    private void Open(string href) => Dialog.Close(K7DialogResult.Ok(href));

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

    /// <summary>The app on this device takes the values that replace the choices.</summary>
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

        await ApplyInterfaceAsync(choices
            .Where(choice => choice.Section == InheritedSettingsSectionNames.Interface)
            .Select(choice => choice.Name)
            .ToHashSet());
    }

    private async Task ApplyInterfaceAsync(HashSet<string> names)
    {
        if (names.Count == 0)
            return;

        ThemeService.Update(await UserPreferencesService.GetAppearancePreferencesAsync());

        if (names.Contains(InterfaceSettingNames.Navigation))
            await CustomNavStore.ReloadAsync();

        if (names.Contains(InterfaceSettingNames.Home))
            await HomeFeedStore.ResetAndReloadAsync();

        // Texts are loaded with the app: another language starts it again.
        if (names.Contains(InterfaceSettingNames.Language)
            && await ServerInfoService.GetServerInfoAsync() is { } server
            && server.DefaultLanguage != CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
        {
            await JS.InvokeVoidAsync("blazorCulture.set", server.DefaultLanguage);
            Navigation.NavigateTo(Navigation.Uri, forceLoad: true);
        }
    }
}
