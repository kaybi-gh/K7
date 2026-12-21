using System.Text.Json.Nodes;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.UnitTests.Common.Settings;

[TestFixture]
public class InheritedSettingsOverridesTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _libraryId = Guid.NewGuid();
    private InMemorySettings _settings = null!;

    [SetUp]
    public void SetUp() => _settings = new InMemorySettings();

    [Test]
    public async Task GetOverrides_ShouldBeEmpty_WhenNothingWasChosen()
    {
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 30 });

        (await ReadAsync(InheritedSettingsSections.VideoPlayer)).Should().BeEmpty();
    }

    [Test]
    public async Task GetOverrides_ShouldGiveBothValues_WhenASettingWasChosen()
    {
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 30 });
        await PatchAsync(InheritedSettingsSections.VideoPlayer, "skipBackSeconds", 15);

        var choice = (await ReadAsync(InheritedSettingsSections.VideoPlayer)).Should().ContainSingle().Subject;

        choice.Name.Should().Be("skipBackSeconds");
        choice.Value!.GetValue<int>().Should().Be(15);
        choice.Inherited!.GetValue<int>().Should().Be(30);
    }

    [Test]
    public async Task GetOverrides_ShouldKeepTheChoice_WhenTheServerAlignsOnIt()
    {
        await PatchAsync(InheritedSettingsSections.VideoPlayer, "skipBackSeconds", 15);
        _settings.SetServer(InheritedSettingsSections.VideoPlayer, new VideoPlayerSettingsDto { SkipBackSeconds = 15 });

        (await ReadAsync(InheritedSettingsSections.VideoPlayer)).Should().ContainSingle();
    }

    [Test]
    public async Task GetOverrides_ShouldInheritTheGlobalChoice_WhenReadForOneLibrary()
    {
        await PatchAsync(InheritedSettingsSections.TrackSelection, "preferredAudioLanguage", "de");
        (await ReadAsync(InheritedSettingsSections.TrackSelection, _libraryId)).Should().BeEmpty();

        await PatchAsync(InheritedSettingsSections.TrackSelection, "preferredAudioLanguage", "ja", _libraryId);

        var choice = (await ReadAsync(InheritedSettingsSections.TrackSelection, _libraryId)).Should().ContainSingle().Subject;
        choice.Value!.GetValue<string>().Should().Be("ja");
        choice.Inherited!.GetValue<string>().Should().Be("de");
    }

    private Task<IReadOnlyList<SettingOverride>> ReadAsync(InheritedSettingsSection section, Guid? libraryId = null) =>
        _settings.Inherited.GetOverridesAsync(section, new SettingsScope(_userId, LibraryId: libraryId));

    private Task PatchAsync(InheritedSettingsSection section, string name, JsonNode value, Guid? libraryId = null) =>
        _settings.Inherited.PatchAsync(
            section,
            new SettingsScope(_userId, LibraryId: libraryId),
            new SettingsPatchDto { Values = new JsonObject { [name] = value } });
}
