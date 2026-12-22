using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class VideoSettingsSectionsTests
{
    private IStringLocalizer _localizer = null!;

    [SetUp]
    public void SetUp()
    {
        _localizer = Substitute.For<IStringLocalizer>();
        _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
    }

    [TestCase("/settings/video-playback/")]
    [TestCase("/admin/video-playback/")]
    public void Search_ShouldListTheVideoSubPagesInTheSameOrder(string basePath) =>
        SectionsOf(basePath).Where(section => section != VideoSettingsSections.Advanced)
            .Should().Equal(VideoSettingsSections.Build(_localizer, _localizer).Select(section => section.Key));

    [TestCase("/settings/audio-player/")]
    [TestCase("/admin/audio-playback/")]
    public void Search_ShouldListTheAudioSubPagesInTheSameOrder(string basePath) =>
        SectionsOf(basePath).Should().Equal(AudioSettingsSections.Build(_localizer).Select(section => section.Key));

    [Test]
    public void Resolve_ShouldLeadToTheSubPageOfTheGroup()
    {
        foreach (var section in VideoSettingsSections.Build(_localizer, _localizer))
            VideoSettingsSections.Groups(section, _localizer).Should().OnlyContain(group => VideoSettingsSections.Resolve(group.Key) == section.Key);

        foreach (var section in AudioSettingsSections.Build(_localizer))
            AudioSettingsSections.Groups(section, _localizer).Should().OnlyContain(group => AudioSettingsSections.Resolve(group.Key) == section.Key);
    }

    private static IEnumerable<string> SectionsOf(string basePath) =>
        SettingsCatalog.Pages
            .Where(page => page.Href.StartsWith(basePath, StringComparison.Ordinal))
            .Select(page => page.Href[basePath.Length..]);
}
