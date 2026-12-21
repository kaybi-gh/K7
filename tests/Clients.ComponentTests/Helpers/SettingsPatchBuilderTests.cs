using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class SettingsPatchBuilderTests
{
    [Test]
    public void Create_ShouldNameOnlyChangedSettings()
    {
        var saved = new VideoPlayerSettingsDto();

        var patch = SettingsPatchBuilder.Create(
            saved, saved with { SkipBackSeconds = 15, IntroSkipBehavior = IntroSkipBehavior.AutoSkip });

        patch.Values.Select(p => p.Key).Should().BeEquivalentTo("skipBackSeconds", "introSkipBehavior");
        patch.Values["introSkipBehavior"]!.GetValue<string>().Should().Be("AutoSkip");
    }

    [Test]
    public void Create_ShouldBeEmpty_WhenNothingChanged() =>
        SettingsPatchBuilder.Create(new AudioPlayerSettingsDto(), new AudioPlayerSettingsDto()).IsEmpty.Should().BeTrue();

    [Test]
    public void Create_ShouldSendNull_WhenASettingWasCleared()
    {
        var patch = SettingsPatchBuilder.Create(
            new TrackSelectionPreferencesDto { FallbackAudioLanguage = "en" }, new TrackSelectionPreferencesDto());

        patch.Values.ContainsKey("fallbackAudioLanguage").Should().BeTrue();
        patch.Values["fallbackAudioLanguage"].Should().BeNull();
    }
}
