using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class SettingsAudioPlayerPageTests
{
    private BunitContext _ctx = null!;
    private IUserPreferencesService _preferences = null!;
    private IAudioPlayerService _audio = null!;
    private string? _stored;

    [SetUp]
    public void SetUp()
    {
        _stored = null;
        _audio = Substitute.For<IAudioPlayerService>();
        _preferences = Substitute.For<IUserPreferencesService>();
        _preferences.GetEffectiveAudioPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new AudioPlayerSettingsDto { LoudnessEnabled = true, LimiterEnabled = true });
        _preferences.GetEffectiveAudioPlaybackPolicySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new AudioPlaybackPolicySettingsDto());
        _preferences.GetSettingOverridesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _preferences.PatchUserSettingsAsync(Arg.Any<string>(), Arg.Any<SettingsPatchDto>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var storage = Substitute.For<IDeviceStorageService>();
        storage.Get(PreferenceKeys.DEVICE_SOUND, Arg.Any<string?>()).Returns(_ => _stored);
        storage.When(s => s.Set(PreferenceKeys.DEVICE_SOUND, Arg.Any<string>())).Do(call => _stored = call.ArgAt<string>(1));
        storage.When(s => s.Remove(PreferenceKeys.DEVICE_SOUND)).Do(_ => _stored = null);

        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _ctx.Services.AddSingleton(_audio);
        _ctx.Services.AddSingleton(_preferences);
        _ctx.Services.AddSingleton(storage);
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        _ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        _ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        _ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        _ctx.Services.AddSingleton(Substitute.For<IMusicRadioPlaybackService>());
        _ctx.Services.AddSingleton(Substitute.For<IServerPreferencesService>());
        _ctx.Services.AddSingleton(Substitute.For<IMusicSessionStore>());
        _ctx.Services.AddSingleton(Substitute.For<IMusicSessionApi>());
        _ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        _ctx.Services.AddSingleton(Substitute.For<IPlaylistService>());
        _ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        _ctx.Services.AddSingleton(Substitute.For<ISyncPlayService>());
        _ctx.Services.AddSingleton(Substitute.For<ISharedProfileSessionService>());
        _ctx.Services.AddSingleton(Substitute.For<IConnectivityService>());
        _ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        _ctx.Services.AddSingleton<AutoplayService>();
        _ctx.Services.AddSingleton<AudioPlayerSettingsApplier>();
        _ctx.Services.AddSingleton<MusicSessionPersistenceService>();
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public async Task Page_ShouldKeepTheLimiterOnTheDevice_WhenItIsChangedWithAnAccountSetting()
    {
        var cut = Render();

        await cut.InvokeAsync(() => Change(cut, settings => settings with { LimiterEnabled = false, LoudnessTargetLufs = -10 }));

        _stored.Should().Contain("\"LimiterEnabled\":false");
        _audio.Received().SetLimiterEnabled(false);
        cut.WaitForAssertion(() => Patches().Should().ContainSingle()
            .Which.Values!.Select(value => value.Key).Should().Equal("loudnessTargetLufs"), TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task Page_ShouldForgetTheChoiceOfTheDevice_WhenTheSettingFollowsTheServer()
    {
        _stored = """{"LimiterEnabled":false}""";
        var cut = Render();
        var overrides = cut.FindComponents<CascadingValue<SettingOverrides?>>()[0].Instance.Value!;
        var choice = overrides.Find(SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LimiterEnabled)))!;

        await cut.InvokeAsync(() => overrides.FollowServerAsync(choice));

        choice.Inherited!.GetValue<bool>().Should().BeTrue();
        _stored.Should().BeNull();
        _audio.Received().SetLimiterEnabled(true);
    }

    private IRenderedComponent<SettingsAudioPlayerPage> Render() =>
        _ctx.Render<SettingsAudioPlayerPage>(parameters => parameters.Add(page => page.Section, AudioSettingsSections.Sound));

    private static Task Change(IRenderedComponent<SettingsAudioPlayerPage> cut, Func<AudioPlayerSettingsDto, AudioPlayerSettingsDto> change)
    {
        var fields = cut.FindComponents<AudioPlayerExperienceSettingsFields>()[0].Instance;
        return fields.SettingsChanged.InvokeAsync(change(fields.Settings!));
    }

    private IEnumerable<SettingsPatchDto> Patches() => _preferences.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IUserPreferencesService.PatchUserSettingsAsync)
            && (string)call.GetArguments()[0]! == InheritedSettingsSectionNames.AudioPlayer)
        .Select(call => (SettingsPatchDto)call.GetArguments()[1]!);
}
