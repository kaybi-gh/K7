using System.Globalization;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsGeneralPage : IDisposable
{
    private readonly string _currentCulture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    private string _serverDefaultLanguage = "en";
    private bool _hasLanguageOverride;
    private bool _resetting;
    private AppearanceSettingsPanel? _appearancePanel;

    [Inject] private SettingsPageMemory Memory { get; set; } = default!;

    private string ActiveSection => InterfaceSettingsSections.Current(NavigationManager) switch
    {
        InterfaceSettingsSections.MediaPages => InterfaceSettingsSections.MediaPages,
        InterfaceSettingsSections.AudioPlayer => InterfaceSettingsSections.AudioPlayer,
        InterfaceSettingsSections.VideoPlayer => InterfaceSettingsSections.VideoPlayer,
        _ => InterfaceSettingsSections.Appearance
    };

    /// <summary>Media pages and the two players are parts of the appearance settings, shown by the same panel.</summary>
    private AppearancePanelSection PanelSection => ActiveSection switch
    {
        InterfaceSettingsSections.MediaPages => AppearancePanelSection.MediaPages,
        InterfaceSettingsSections.AudioPlayer => AppearancePanelSection.AudioPlayer,
        InterfaceSettingsSections.VideoPlayer => AppearancePanelSection.VideoPlayer,
        _ => AppearancePanelSection.Look
    };

    /// <summary>Reset only covers the sub-page on screen.</summary>
    private bool ResetDisabled =>
        (PanelSection != AppearancePanelSection.Look || !_hasLanguageOverride)
        && (_appearancePanel?.IsOnDefaults ?? true);

    private SettingOverrides? LanguageOverrides => SettingOverrides.For(
        _hasLanguageOverride,
        AppearanceChoices.Choice(InterfaceSettingNames.Language, _currentCulture, _serverDefaultLanguage),
        FollowServerLanguageAsync);

    protected override void OnInitialized()
    {
        NavigationManager.LocationChanged += OnLocationChanged;
    }

    protected override async Task OnInitializedAsync()
    {
        if ((await Memory.LoadAsync()).Language is { } language)
        {
            _serverDefaultLanguage = language.ServerDefault;
            _hasLanguageOverride = language.IsOwn;
        }

        try
        {
            var serverInfo = await ServerInfoService.GetServerInfoAsync();
            if (serverInfo is not null)
            {
                _serverDefaultLanguage = serverInfo.DefaultLanguage;
            }

            var userLanguage = await UserService.GetUserLanguageAsync();
            _hasLanguageOverride = !string.IsNullOrEmpty(userLanguage);
            await Memory.SaveLanguageAsync(new SettingsLanguageChoice(_serverDefaultLanguage, _hasLanguageOverride));
        }
        catch
        {
            // Best effort
        }
    }

    public void Dispose()
    {
        NavigationManager.LocationChanged -= OnLocationChanged;
    }

    // The sub-pages are the same page: render again when only the address changes.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);

    // The panel saves on its own: being told is enough to show its new state.
    private void OnAppearanceStateChanged()
    {
    }

    private async Task OnCultureChanged(string culture)
    {
        try
        {
            await UserService.UpdateUserLanguageAsync(culture);
            _hasLanguageOverride = true;
            await Memory.SaveLanguageAsync(new SettingsLanguageChoice(_serverDefaultLanguage, IsOwn: true));
        }
        catch
        {
            // Best effort
        }

        await JSRuntime.InvokeVoidAsync("blazorCulture.set", culture);
        NavigationManager.NavigateTo(NavigationManager.Uri, forceLoad: true);
    }

    private async Task FollowServerLanguageAsync()
    {
        try
        {
            await UserService.DeleteUserLanguageAsync();
        }
        catch (HttpRequestException ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return;
        }

        _hasLanguageOverride = false;
        await Memory.SaveLanguageAsync(new SettingsLanguageChoice(_serverDefaultLanguage, IsOwn: false));
        if (_serverDefaultLanguage == _currentCulture)
        {
            StateHasChanged();
            return;
        }

        await JSRuntime.InvokeVoidAsync("blazorCulture.set", _serverDefaultLanguage);
        NavigationManager.NavigateTo(NavigationManager.Uri, forceLoad: true);
    }

    private async Task ResetToDefaultsAsync()
    {
        if (_resetting || ResetDisabled)
            return;

        _resetting = true;
        try
        {
            await ResetAppearanceAsync();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _resetting = false;
        }
    }

    private async Task ResetAppearanceAsync()
    {
        // The language has its panel on the appearance sub-page: resetting another one leaves it.
        var resetsLanguage = PanelSection == AppearancePanelSection.Look;
        if (resetsLanguage)
        {
            try
            {
                await UserService.DeleteUserLanguageAsync();
            }
            catch
            {
                // Best effort
            }
        }

        if (_appearancePanel is not null)
            await _appearancePanel.ResetAsync();

        Snackbar.Add(L["GeneralResetSuccess"], K7Severity.Success);
        if (!resetsLanguage)
            return;

        _hasLanguageOverride = false;
        await Memory.SaveLanguageAsync(new SettingsLanguageChoice(_serverDefaultLanguage, IsOwn: false));

        if (!string.Equals(_currentCulture, _serverDefaultLanguage, StringComparison.OrdinalIgnoreCase))
        {
            await JSRuntime.InvokeVoidAsync("blazorCulture.set", _serverDefaultLanguage);
            NavigationManager.NavigateTo(NavigationManager.Uri, forceLoad: true);
        }
    }
}
