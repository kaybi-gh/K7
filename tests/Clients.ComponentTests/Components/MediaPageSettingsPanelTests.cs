using AngleSharp.Dom;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MediaPageSettingsPanelTests
{
    private BunitContext _ctx = null!;
    private ThemeService _theme = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddLocalization();
        _theme = new ThemeService();
        _ctx.Services.AddSingleton(_theme);
        var device = Substitute.For<IDeviceService>();
        device.GetDeviceTypeAsync().Returns(DeviceType.Desktop);
        _ctx.Services.AddSingleton(device);
        var stored = Substitute.For<IUserPreferencesService>();
        stored.GetAppearancePreferencesAsync(Arg.Any<CancellationToken>()).Returns(_ => _theme.Preferences);
        _ctx.Services.AddSingleton(stored);
        _ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        _ctx.Services.AddSingleton(Substitute.For<IServerInfoService>());
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Change_ShouldOnlyTouchThePickedPage()
    {
        var cut = Render(new AppearancePreferencesDto { Default = { MediaPageHero = MediaHeroStyle.Banner } });

        Pick(cut, "[id$='MediaPageHero']", 1);

        Shown.PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
        Shown.PageSkin(MediaPageKind.Series).Hero.Should().Be(MediaHeroStyle.Banner);
        Shown.PageSkin(MediaPageKind.Album).Hero.Should().Be(MediaHeroStyle.Simple);
    }

    [Test]
    public void Rows_ShouldBeSetOneByOne()
    {
        var cut = Render(new AppearancePreferencesDto());

        Row(cut, 0).QuerySelectorAll("[role=radio]")[1].Click();
        Row(cut, 1).QuerySelector("input")!.Change(false);

        var page = Shown.PageSkin(MediaPageKind.Movie);
        page.IsGrid(MediaPageRows.Cast).Should().BeTrue();
        page.IsGrid(MediaPageRows.Similar).Should().BeFalse();
        page.Shows(MediaPageRows.Reviews).Should().BeFalse();
        // A hidden row has no style to pick, and the sketch marks the row that changed.
        Row(cut, 1).QuerySelectorAll("[role=radio]").Should().BeEmpty();
        cut.FindAll(".sp-row-title").Should().NotContain(row => row.GetAttribute("data-row") == "Reviews");
    }

    [Test]
    public void Device_ShouldFollowTheSharedPage_UntilItIsSetApart()
    {
        var cut = Render(new AppearancePreferencesDto { DeviceOverrides = { [DeviceType.Phone] = new AppearanceSettingsDto { ThemeId = "midnight" } } });

        Pick(cut, "[id$='MediaPageHero']", 2);
        On(DeviceType.Phone).PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Banner);

        PickDevice(cut, 2);
        Pick(cut, "[id$='MediaPageHero']", 1);
        PickDevice(cut, 0);
        Pick(cut, "[id$='MediaPageHero']", 0);

        On(DeviceType.Phone).PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
        On(DeviceType.Phone).ThemeId.Should().Be("midnight");
        On(DeviceType.TV).PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Fade);
    }

    [Test]
    public void Reset_ShouldFollowTheServerAgain_WhenNothingIsLeft()
    {
        _theme.SetServerSkins(new ServerSkinsDto { Default = new AppearanceSettingsDto { MediaPageHero = MediaHeroStyle.Cut } });
        var cut = Render(new AppearancePreferencesDto());
        cut.FindAll(".settings-device-note button").Should().BeEmpty();

        Pick(cut, "[id$='MediaPageHero']", 2);
        _theme.Preferences.Default.IsMediaPagesDefault.Should().BeFalse();
        Shown.PageSkin(MediaPageKind.Series).Hero.Should().Be(MediaHeroStyle.Cut);

        cut.Find(".settings-device-note button").Click();

        _theme.Preferences.Default.IsMediaPagesDefault.Should().BeTrue();
        Shown.PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
        cut.FindAll(".settings-device-note button").Should().BeEmpty();
    }

    [Test]
    public void Change_ShouldFollowTheServerAgain_WhenThePageIsBackToItsLook()
    {
        var cut = Render(new AppearancePreferencesDto());

        Pick(cut, "[id$='MediaPageHero']", 2);
        Pick(cut, "[id$='MediaPageHero']", 0);
        Row(cut, 0).QuerySelectorAll("[role=radio]")[1].Click();
        _theme.Preferences.Default.IsMediaPagesDefault.Should().BeFalse();
        Row(cut, 0).QuerySelectorAll("[role=radio]")[0].Click();

        _theme.Preferences.Default.IsMediaPagesDefault.Should().BeTrue();
    }

    [Test]
    public void Reset_ShouldDropTheSetOfADevice_WhenItIsLikeTheSharedOne()
    {
        var cut = Render(new AppearancePreferencesDto());

        PickDevice(cut, 4);
        Pick(cut, "[id$='MediaPageHeroSize']", 1);
        _theme.Preferences.DeviceOverrides.Should().ContainKey(DeviceType.TV);

        cut.Find(".settings-device-note button").Click();

        _theme.Preferences.DeviceOverrides.Should().BeEmpty();
    }

    [Test]
    public void Copy_ShouldTakeTheHeader_AndLeaveTheRows()
    {
        var cut = Render(new AppearancePreferencesDto());
        Pick(cut, "[id$='MediaPageHero']", 2);
        Row(cut, 0).QuerySelector("input")!.Change(false);

        cut.Find(".skin-settings__section-title button").Click();
        cut.FindAll(".media-page-settings__copy button")[0].Click();

        Shown.PageSkin(MediaPageKind.Series).Hero.Should().Be(MediaHeroStyle.Banner);
        Shown.PageSkin(MediaPageKind.Series).Shows(MediaPageRows.Cast).Should().BeTrue();
        Shown.PageSkin(MediaPageKind.Artist).Hero.Should().Be(MediaHeroStyle.Fade);
    }

    [Test]
    public void SearchResult_ShouldOpenOnAPageThatHasTheSetting()
    {
        _ctx.Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/settings/interface/media-pages#{K7.Clients.Shared.UI.Helpers.SettingIds.Anchor("AppearanceSettingsPanel.MediaPageView")}");

        var cut = Render(new AppearancePreferencesDto());

        cut.FindAll("[id$='MediaPageView']").Should().ContainSingle();
    }

    [Test]
    public void Address_ShouldNameThePage_AndFollowBack()
    {
        var navigation = _ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/settings/interface/media-pages?page=album");
        var cut = Render(new AppearancePreferencesDto());
        cut.FindAll("[id$='MediaPageBackground']").Should().ContainSingle();

        cut.InvokeAsync(() => cut.FindComponent<MediaPageSettings>().Instance.KindChanged.InvokeAsync(MediaPageKind.Collection));
        navigation.Uri.Should().EndWith("/settings/interface/media-pages?page=collection");
        cut.WaitForAssertion(() => cut.FindAll("[id$='MediaPageView']").Should().ContainSingle());

        // What the back button of the browser does.
        navigation.NavigateTo("/settings/interface/media-pages?page=album");
        cut.WaitForAssertion(() => cut.FindAll("[id$='MediaPageBackground']").Should().ContainSingle());

        cut.InvokeAsync(() => cut.FindComponent<MediaPageSettings>().Instance.KindChanged.InvokeAsync(MediaPageKind.Movie));
        navigation.Uri.Should().EndWith("/settings/interface/media-pages");
    }

    [TestCase("nothing")]
    [TestCase("99")]
    [TestCase("")]
    public void Address_ShouldOpenOnMovies_WhenItNamesNoPage(string page)
    {
        _ctx.Services.GetRequiredService<NavigationManager>().NavigateTo($"/settings/interface/media-pages?page={page}");

        Render(new AppearancePreferencesDto()).FindComponent<MediaPageSettings>().Instance.Kind.Should().Be(MediaPageKind.Movie);
    }

    private AppearanceSettingsDto Shown => On(DeviceType.Desktop);

    private AppearanceSettingsDto On(DeviceType device) =>
        _theme.Preferences.Resolve(device).WithServerSkins(_theme.ServerSkins?.Resolve(device));

    private IRenderedComponent<AppearanceSettingsPanel> Render(AppearancePreferencesDto preferences)
    {
        _theme.Apply(preferences, DeviceType.Desktop);
        var cut = _ctx.Render<AppearanceSettingsPanel>(p => p.Add(c => c.Section, AppearancePanelSection.MediaPages));
        cut.WaitForElement(".media-page-settings");
        // The look of the app has its own page.
        cut.FindComponents<CustomThemeList>().Should().BeEmpty();
        return cut;
    }

    private static void Pick(IRenderedComponent<AppearanceSettingsPanel> cut, string row, int option) =>
        cut.FindAll($"{row} [role=radio]")[option].Click();

    private static IElement Row(IRenderedComponent<AppearanceSettingsPanel> cut, int index) =>
        cut.FindAll(".media-page-settings__row")[index];

    private static void PickDevice(IRenderedComponent<AppearanceSettingsPanel> cut, int device) =>
        cut.FindAll(".settings-device-picker [role=radio]")[device].Click();
}
