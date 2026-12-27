using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class PlayerSettingsPanelTests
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
        _ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        _ctx.Services.AddSingleton(Substitute.For<IServerInfoService>());
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Change_ShouldBePickedByItsPicture()
    {
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto());
        cut.FindAll("[id$='AudioProgress'] svg").Should().HaveCount(3);

        Pick(cut, "AudioProgress", 2);
        Pick(cut, "AudioArtwork", 2);
        Pick(cut, "AudioBackground", 1);

        _theme.Preferences.Default.AudioSeek.Should().Be(AudioSeekStyle.PlainRing);
        _theme.Preferences.Default.AudioBackground.Should().Be(AudioPlayerBackground.Gradient);
        _theme.Preferences.Default.IsVideoPlayerDefault.Should().BeTrue();
    }

    /// <summary>Every choice goes with every other one: none hides a row, locks an option or changes another choice.</summary>
    [Test]
    public void Choices_ShouldNeverHideNorChangeEachOther()
    {
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto());
        var rows = cut.FindAll(".skin-settings [role='radiogroup']").Count;

        for (var layout = 0; layout < 3; layout++)
        {
            for (var cover = 0; cover < 3; cover++)
            {
                for (var progress = 0; progress < 3; progress++)
                {
                    Pick(cut, "AudioLayout", layout);
                    Pick(cut, "AudioArtwork", cover);
                    Pick(cut, "AudioProgress", progress);

                    var settings = _theme.Preferences.Default;
                    ((int)AudioPlayerChoices.Layout(settings)).Should().Be(layout);
                    ((int)AudioPlayerChoices.Cover(settings)).Should().Be(cover);
                    ((int)AudioPlayerChoices.Progress(settings)).Should().Be(progress);
                    cut.FindAll(".skin-settings [role='radiogroup']").Should().HaveCount(rows);
                    cut.FindAll(".skin-settings [role='radio'][disabled]").Should().BeEmpty();
                }
            }
        }
    }

    [Test]
    public void Video_ShouldOfferTheMiddleControls_ExceptOnTv()
    {
        var cut = Render(AppearancePanelSection.VideoPlayer, new AppearancePreferencesDto());
        cut.FindAll("[id$='VideoCenterControls']").Should().ContainSingle();

        PickDevice(cut, 4);
        cut.FindAll("[id$='VideoCenterControls']").Should().BeEmpty();

        Pick(cut, "VideoControls", 1);
        _theme.Preferences.Resolve(DeviceType.TV).VideoControls.Should().Be(VideoControlsLayout.Stacked);
        _theme.Preferences.Default.VideoControls.Should().Be(VideoControlsLayout.Inline);
    }

    [Test]
    public void Phone_ShouldOnlyPlaceTheTitle_OnTheSameLine()
    {
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto());
        PickDevice(cut, 2);

        cut.FindAll("[id$='AudioLayout'] [role='radio']").Should().HaveCount(2);
        Pick(cut, "AudioLayout", 1);

        _theme.Preferences.Resolve(DeviceType.Phone).AudioTitle.Should().Be(AudioTitlePosition.Above);
        _theme.Preferences.Default.AudioTitle.Should().Be(AudioTitlePosition.Below);
    }

    [Test]
    public void SharedChange_ShouldReachADevice_ThatOnlySetItsPagesApart()
    {
        var phone = new AppearanceSettingsDto { MediaPageOverrides = { [MediaPageKind.Movie] = new() { Hero = MediaHeroStyle.Cut } } };
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto { DeviceOverrides = { [DeviceType.Phone] = phone } });

        Pick(cut, "AudioProgress", 2);

        var shown = _theme.Preferences.Resolve(DeviceType.Phone);
        shown.AudioSeek.Should().Be(AudioSeekStyle.Bar);
        shown.PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
    }

    [Test]
    public void SharedChange_ShouldLeaveADevice_ThatSetItsPlayerApart()
    {
        var phone = new AppearanceSettingsDto { AudioPlayerOwn = true, AudioSeek = AudioSeekStyle.Ring };
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto { DeviceOverrides = { [DeviceType.Phone] = phone } });

        Pick(cut, "AudioProgress", 2);

        _theme.Preferences.Resolve(DeviceType.Phone).AudioSeek.Should().Be(AudioSeekStyle.Ring);
    }

    [Test]
    public void Reset_ShouldFollowAgain_AndDropAnEmptyDeviceSet()
    {
        _theme.SetServerSkins(new ServerSkinsDto { Default = new AppearanceSettingsDto { AudioSeek = AudioSeekStyle.Bar } });
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto());
        cut.FindAll(".settings-device-note button").Should().BeEmpty();

        PickDevice(cut, 4);
        Pick(cut, "AudioArtwork", 1);
        _theme.Preferences.DeviceOverrides.Should().ContainKey(DeviceType.TV);
        cut.Find(".settings-device-note button").Click();
        cut.WaitForAssertion(() => _theme.Preferences.DeviceOverrides.Should().BeEmpty());

        PickDevice(cut, 0);
        Pick(cut, "AudioArtwork", 1);
        cut.Find(".settings-device-note button").Click();
        cut.WaitForAssertion(() => _theme.Preferences.Default.IsAudioPlayerDefault.Should().BeTrue());
    }

    [Test]
    public void Reset_ShouldKeepTheRestOfADevice()
    {
        var phone = new AppearanceSettingsDto
        {
            AudioPlayerOwn = true,
            AudioSeek = AudioSeekStyle.Ring,
            MediaPageOverrides = { [MediaPageKind.Movie] = new() { Hero = MediaHeroStyle.Cut } }
        };
        var cut = Render(AppearancePanelSection.AudioPlayer, new AppearancePreferencesDto { DeviceOverrides = { [DeviceType.Phone] = phone } });
        PickDevice(cut, 2);

        cut.Find(".settings-device-note button").Click();

        var shown = _theme.Preferences.Resolve(DeviceType.Phone);
        shown.IsAudioPlayerDefault.Should().BeTrue();
        shown.PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
    }

    [Test]
    public void Look_ShouldBePickedPerDevice_WithTheSelectorOfTheMediaPages()
    {
        var cut = Render(AppearancePanelSection.Look, new AppearancePreferencesDto());
        cut.FindAll(".settings-device-picker [role=radio]").Should().HaveCount(5);
        cut.FindAll(".settings-device-note button").Should().BeEmpty();

        PickDevice(cut, 2);
        Pick(cut, "Corners", 2);
        _theme.Preferences.DeviceOverrides.Should().ContainKey(DeviceType.Phone);
        _theme.Preferences.Default.IsLookDefault.Should().BeTrue();

        cut.Find(".settings-device-note button").Click();
        _theme.Preferences.DeviceOverrides.Should().BeEmpty();
    }

    [Test]
    public void LookOfADevice_ShouldFollowTheSharedOne_AndKeepItsPages_WhenOnlyItsPagesAreItsOwn()
    {
        var phone = new AppearanceSettingsDto { MediaPageOverrides = { [MediaPageKind.Movie] = new() { Hero = MediaHeroStyle.Cut } } };
        var cut = Render(AppearancePanelSection.Look, new AppearancePreferencesDto { DeviceOverrides = { [DeviceType.Phone] = phone } });

        Pick(cut, "Corners", 2);
        _theme.Preferences.Default.CornerStyle.Should().Be(AppearanceCornerStyle.Round);
        _theme.Preferences.Resolve(DeviceType.Phone).CornerStyle.Should().Be(AppearanceCornerStyle.Round);

        PickDevice(cut, 2);
        cut.FindAll(".settings-device-note button").Should().BeEmpty("its look is the shared one");
        Pick(cut, "Corners", 0);
        _theme.Preferences.Resolve(DeviceType.Phone).CornerStyle.Should().NotBe(AppearanceCornerStyle.Round);
        cut.WaitForElement(".settings-device-note button").Click();

        cut.WaitForAssertion(() => _theme.Preferences.Resolve(DeviceType.Phone).CornerStyle.Should().Be(AppearanceCornerStyle.Round));
        var shown = _theme.Preferences.Resolve(DeviceType.Phone);
        shown.PageSkin(MediaPageKind.Movie).Hero.Should().Be(MediaHeroStyle.Cut);
    }

    private IRenderedComponent<AppearanceSettingsPanel> Render(AppearancePanelSection section, AppearancePreferencesDto preferences)
    {
        _theme.Apply(preferences, DeviceType.Desktop);
        var cut = _ctx.Render<AppearanceSettingsPanel>(p => p.Add(c => c.Section, section));
        cut.WaitForElement(".settings-device-picker");
        return cut;
    }

    private static void Pick(IRenderedComponent<AppearanceSettingsPanel> cut, string setting, int option) =>
        cut.FindAll($"[id$='{setting}'] [role=radio]")[option].Click();

    private static void PickDevice(IRenderedComponent<AppearanceSettingsPanel> cut, int device) =>
        cut.FindAll(".settings-device-picker [role=radio]")[device].Click();
}
