using System.Globalization;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class SettingsGeneralPageTests
{
    private BunitContext _ctx = null!;
    private IUserAdminService _users = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization();

        var theme = new ThemeService();
        var preferences = new AppearancePreferencesDto();
        preferences.Default.MediaPageHero = MediaHeroStyle.Banner;
        preferences.Default.CornerStyle = AppearanceCornerStyle.Square;
        theme.Apply(preferences, DeviceType.Desktop);
        _ctx.Services.AddSingleton(theme);

        var device = Substitute.For<IDeviceService>();
        device.GetDeviceTypeAsync().Returns(DeviceType.Desktop);
        _ctx.Services.AddSingleton(device);
        var stored = Substitute.For<IUserPreferencesService>();
        stored.GetAppearancePreferencesAsync(Arg.Any<CancellationToken>()).Returns(_ => theme.Preferences);
        _ctx.Services.AddSingleton(stored);

        // The account chose the language on screen, and the server has the same one: no reload.
        _users = Substitute.For<IUserAdminService>();
        _users.GetUserLanguageAsync().ReturnsForAnyArgs(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        _ctx.Services.AddSingleton(_users);
        var access = Substitute.For<IFeatureAccessService>();
        access.GetRoleAsync().Returns(Roles.Guest);
        _ctx.Services.AddSingleton(access);

        _ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        _ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        _ctx.Services.AddSingleton(Substitute.For<IServerInfoService>());
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        _ctx.Services.AddSingleton(Substitute.For<IDiscoveryService>());
        _ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        _ctx.Services.AddSingleton(Substitute.For<AuthenticationStateProvider>());
        _ctx.Services.AddSingleton<SettingsPageMemory>();
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [TestCase(InterfaceSettingsSections.MediaPages, 0)]
    [TestCase(InterfaceSettingsSections.Appearance, 1)]
    public async Task Reset_ShouldOnlyTouchTheLanguage_OnTheSubPageThatSetsIt(string section, int expected)
    {
        _ctx.Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"{InterfaceSettingsSections.SettingsBasePath}/{section}");
        var cut = _ctx.Render<SettingsGeneralPage>();
        var bar = cut.FindComponent<K7SettingsActionBar>();
        bar.Instance.ResetDisabled.Should().BeFalse();

        await cut.InvokeAsync(() => bar.Instance.OnResetToDefaults.InvokeAsync());

        _users.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IUserAdminService.DeleteUserLanguageAsync))
            .Should().Be(expected);
    }
}
