using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class SettingsMirrorTests
{
    [TestCase("/settings/interface", "/admin/interface")]
    [TestCase("/settings/navigation", "/admin/navigation")]
    [TestCase("/settings/video-playback/theme-songs", "/admin/video-playback/theme-songs")]
    [TestCase("/settings/audio-player/sound", "/admin/audio-playback/sound")]
    [TestCase("/settings/video-playback/subtitles", "/admin/video-playback/subtitles")]
    [TestCase("/settings/content/libraries", "/admin/libraries")]
    [TestCase("/settings/scrobbling", "/admin/scrobbling")]
    [TestCase("/settings/device/troubleshooting", "/admin/reports")]
    public void GetCounterpart_ShouldLeadToTheAdminSubPage_WhenOnPersonalSettings(string path, string expected)
    {
        var result = SettingsMirror.GetCounterpart(path, out var toAdmin);

        result.Should().Be(expected);
        toAdmin.Should().BeTrue();
    }

    [TestCase("/admin/interface/home", "/settings/interface/home")]
    [TestCase("/admin/audio-playback", "/settings/audio-player")]
    [TestCase("/admin/video-playback/tracks", "/settings/video-playback/tracks")]
    [TestCase("/admin/reports", "/settings/device/troubleshooting")]
    public void GetCounterpart_ShouldLeadToThePersonalSubPage_WhenOnAdmin(string path, string expected)
    {
        var result = SettingsMirror.GetCounterpart(path, out var toAdmin);

        result.Should().Be(expected);
        toAdmin.Should().BeFalse();
    }

    [TestCase("/settings/device")]
    [TestCase("/settings/account")]
    [TestCase("/admin/users")]
    [TestCase("/settings/interfaces")]
    [TestCase("/")]
    public void GetCounterpart_ShouldReturnNull_WhenThePageHasNoMirror(string path)
    {
        SettingsMirror.GetCounterpart(path, out _).Should().BeNull();
    }

    [TestCase("/settings/navigation/explore", null)]
    [TestCase("/settings/content/libraries", "ToLibraries")]
    [TestCase("/settings/scrobbling", "ToScrobbling")]
    public void GetLabelKey_ShouldOnlyTalkOfTheDefaultExperience_WhenThePageSetsIt(string path, string? expected)
    {
        SettingsMirror.GetLabelKey(path, toAdmin: true).Should().Be(expected);
    }
}
