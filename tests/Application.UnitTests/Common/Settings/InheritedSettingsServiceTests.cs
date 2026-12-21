using System.Text.Json.Nodes;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Settings;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.UnitTests.Common.Settings;

[TestFixture]
public class InheritedSettingsServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private InMemorySettings _settings = null!;

    private SettingsScope Scope => new(_userId);

    [SetUp]
    public void SetUp() => _settings = new InMemorySettings();

    [Test]
    public async Task GetEffective_ShouldFollowNewServerDefault_WhenAnotherSettingWasChosen()
    {
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipForwardSeconds = 10 });
        await PatchVideoAsync("skipBackSeconds", 15);

        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipForwardSeconds = 45 });

        var effective = await ReadVideoAsync();
        effective.SkipBackSeconds.Should().Be(15);
        effective.SkipForwardSeconds.Should().Be(45);
    }

    [Test]
    public async Task GetEffective_ShouldKeepChoice_WhenServerAlignedOnItThenMovedAway()
    {
        await PatchVideoAsync("skipBackSeconds", 15);
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 15 });
        await PatchVideoAsync("skipForwardSeconds", 20);

        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 30 });

        (await ReadVideoAsync()).SkipBackSeconds.Should().Be(15);
    }

    [Test]
    public async Task Patch_ShouldRecordChoice_WhenValueEqualsServerDefault()
    {
        await PatchVideoAsync("skipBackSeconds", 10);
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 30 });

        (await ReadVideoAsync()).SkipBackSeconds.Should().Be(10);
    }

    [Test]
    public async Task Patch_ShouldFollowServerAgain_WhenAsked()
    {
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 30 });
        await PatchVideoAsync("skipBackSeconds", 15);

        await _settings.Inherited.PatchAsync(
            InheritedSettingsSections.VideoPlayer, Scope, new SettingsPatchDto { FollowServer = ["skipBackSeconds"] });

        (await ReadVideoAsync()).SkipBackSeconds.Should().Be(30);
        _settings.Own(_userId, UserSettingKeys.VideoPlayerSettings).Should().BeNull();
    }

    [Test]
    public async Task Patch_ShouldReadEnumNames_AsClientsSendThem()
    {
        await PatchVideoAsync("introSkipBehavior", "AutoSkip");

        (await ReadVideoAsync()).IntroSkipBehavior.Should().Be(IntroSkipBehavior.AutoSkip);
    }

    [Test]
    public async Task Patch_ShouldKeepNull_WhenNullIsAChoice()
    {
        _settings.SetServer(
            InheritedSettingsSections.TrackSelection,
            new TrackSelectionPreferencesDto { FallbackAudioLanguage = "en" });

        await _settings.Inherited.PatchAsync(
            InheritedSettingsSections.TrackSelection,
            Scope,
            new SettingsPatchDto { Values = new JsonObject { ["fallbackAudioLanguage"] = null } });

        var effective = await _settings.Inherited.GetEffectiveAsync(InheritedSettingsSections.TrackSelection, Scope);
        effective.FallbackAudioLanguage.Should().BeNull();
    }

    [Test]
    public async Task Patch_ShouldRecordBandsWithPreset_WhenOnlyThePresetChanged()
    {
        _settings.SetServer(InheritedSettingsSections.AudioPlayer, Eq("rock", 4));
        await _settings.Inherited.PatchAsync(
            InheritedSettingsSections.AudioPlayer,
            Scope,
            new SettingsPatchDto { Values = new JsonObject { ["eqPresetName"] = "custom" } });

        _settings.SetServer(InheritedSettingsSections.AudioPlayer, Eq("jazz", 1));

        var effective = await _settings.Inherited.GetEffectiveAsync(InheritedSettingsSections.AudioPlayer, Scope);
        effective.EqPresetName.Should().Be("custom");
        effective.EqBands[0].Should().Be(4);
    }

    [TestCase("nope", 1)]
    [TestCase("skipBackSeconds", "ten")]
    [TestCase("skipBackSeconds", null)]
    [TestCase("subtitleFontColor", null)]
    [TestCase("inactivityPromptAfterEpisodes", 50)]
    public async Task Patch_ShouldRefuse_WhenSettingOrValueIsInvalid(string name, object? value)
    {
        var patch = () => PatchVideoAsync(name, value);

        await patch.Should().ThrowAsync<ValidationException>();
        _settings.Own(_userId, UserSettingKeys.VideoPlayerSettings).Should().BeNull();
    }

    [Test]
    public async Task Replace_ShouldRecordOnlyWhatDiffers_WhenAnOlderClientSendsEverything()
    {
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipForwardSeconds = 20 });
        var shown = await ReadVideoAsync();
        await _settings.Inherited.ReplaceAsync(
            InheritedSettingsSections.VideoPlayer, Scope, shown with { SkipBackSeconds = 15 });

        var stored = JsonNode.Parse(_settings.Own(_userId, UserSettingKeys.VideoPlayerSettings)!)!.AsObject();

        stored.Select(p => p.Key).Should().Equal(nameof(VideoPlayerSettingsDto.SkipBackSeconds));
    }

    [Test]
    public async Task GetEffective_ShouldStackLibraryScopes_WhenEachDecidesOneSetting()
    {
        var libraryId = Guid.NewGuid();
        var library = Scope with { LibraryId = libraryId };
        _settings.SetServer(
            InheritedSettingsSections.TrackSelection,
            new TrackSelectionPreferencesDto { PreferredAudioLanguage = "fr", SubtitleLanguageWhenOtherAudio = "fr" });
        _settings.SetServer(
            InheritedSettingsSections.TrackSelection,
            new TrackSelectionPreferencesDto { PreferredAudioLanguage = "ja", SubtitleLanguageWhenOtherAudio = "fr" },
            libraryId);
        await _settings.Inherited.PatchAsync(
            InheritedSettingsSections.TrackSelection,
            Scope,
            new SettingsPatchDto { Values = new JsonObject { ["subtitleLanguageWhenOtherAudio"] = "en" } });

        var effective = await _settings.Inherited.GetEffectiveAsync(InheritedSettingsSections.TrackSelection, library);

        effective.PreferredAudioLanguage.Should().Be("ja");
        effective.SubtitleLanguageWhenOtherAudio.Should().Be("en");
    }

    [Test]
    public async Task Patch_ShouldWriteToSharedProfile_WhenOneIsActive()
    {
        var profileId = Guid.NewGuid();
        var scope = new SettingsScope(_userId, profileId);

        await _settings.Inherited.PatchAsync(
            InheritedSettingsSections.VideoPlaybackPolicy,
            scope,
            new SettingsPatchDto { Values = new JsonObject { ["minResumePercent"] = 12 } });

        _settings.Own(profileId, UserSettingKeys.VideoPlaybackPolicy).Should().NotBeNull();
        _settings.Own(_userId, UserSettingKeys.VideoPlaybackPolicy).Should().BeNull();
        (await _settings.Inherited.GetEffectiveAsync(InheritedSettingsSections.VideoPlaybackPolicy, scope))
            .MinResumePercent.Should().Be(12);
    }

    private static AudioPlayerSettingsDto Eq(string preset, double gain) =>
        new() { EqPresetName = preset, EqBands = Enumerable.Repeat(gain, 10).ToArray() };

    private Task PatchVideoAsync(string name, object? value) =>
        _settings.Inherited.PatchAsync(
            InheritedSettingsSections.VideoPlayer,
            Scope,
            new SettingsPatchDto { Values = new JsonObject { [name] = JsonValue.Create(value) } });

    private Task<VideoPlayerSettingsDto> ReadVideoAsync() =>
        _settings.Inherited.GetEffectiveAsync(InheritedSettingsSections.VideoPlayer, Scope);
}
