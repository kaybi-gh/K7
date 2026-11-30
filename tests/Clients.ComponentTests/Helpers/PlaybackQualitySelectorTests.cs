using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PlaybackQualitySelectorTests
{
    private static readonly IReadOnlyList<VideoQualityOption> Ladder =
        VideoQualityOption.BuildOptionsForResolution(VideoResolutionIdentifier._1080p);

    [Test]
    public void Effective_ShouldStayOnOriginal_WhenNothingIsStored()
    {
        PlaybackQualitySelector.Effective(null, isCellular: true, canTranscode: true)
            .Should().Be(PlaybackQualityPreference.Original);
    }

    [Test]
    public void Effective_ShouldUseCellular_WhenTheLinkIsCellular()
    {
        var settings = new VideoPlayerSettingsDto
        {
            NetworkQuality = PlaybackQualityPreference.Original,
            CellularQuality = PlaybackQualityPreference.Auto
        };

        PlaybackQualitySelector.Effective(settings, isCellular: true, canTranscode: true)
            .Should().Be(PlaybackQualityPreference.Auto);
        PlaybackQualitySelector.Effective(settings, isCellular: false, canTranscode: true)
            .Should().Be(PlaybackQualityPreference.Original);
    }

    [Test]
    public void UsesCellularQuality_ShouldPreferWifi_WhenBothRadiosAreUp()
    {
        PlaybackQualitySelector.UsesCellularQuality(
                cellularReported: true,
                wifiReported: true,
                ethernetReported: false)
            .Should().BeFalse();
    }

    [Test]
    public void UsesCellularQuality_ShouldUseCellular_WhenItIsTheOnlyRadio()
    {
        PlaybackQualitySelector.UsesCellularQuality(
                cellularReported: true,
                wifiReported: false,
                ethernetReported: false)
            .Should().BeTrue();
    }

    [Test]
    public void UsesCellularQuality_ShouldPreferEthernet_WhenMobileDataIsAlsoOn()
    {
        PlaybackQualitySelector.UsesCellularQuality(
                cellularReported: true,
                wifiReported: false,
                ethernetReported: true)
            .Should().BeFalse();
    }

    [Test]
    public void Effective_ShouldStayOnTheCopy_WhenTranscodeIsNotAllowed()
    {
        var settings = new VideoPlayerSettingsDto
        {
            NetworkQuality = PlaybackQualityPreference.Auto,
            CellularQuality = PlaybackQualityPreference.P720
        };

        PlaybackQualitySelector.Effective(settings, isCellular: false, canTranscode: false)
            .Should().Be(PlaybackQualityPreference.Original);
        PlaybackQualitySelector.Effective(settings, isCellular: true, canTranscode: false)
            .Should().Be(PlaybackQualityPreference.Original);
    }

    [Test]
    public void Select_ShouldKeepAShorterFileOnOriginal_WhenTheCapIsTaller()
    {
        var picked = PlaybackQualitySelector.Select(Ladder, PlaybackQualityPreference.P2160);

        picked.Should().NotBeNull();
        picked!.IsOriginal.Should().BeTrue();
    }

    [Test]
    public void Select_ShouldPickTheEncode_WhenTheCapIsAtOrBelowTheFile()
    {
        var sameHeight = PlaybackQualitySelector.Select(Ladder, PlaybackQualityPreference.P1080);
        var lower = PlaybackQualitySelector.Select(Ladder, PlaybackQualityPreference.P720);

        sameHeight!.IsOriginal.Should().BeFalse();
        sameHeight.Label.Should().Be("1080p");
        lower!.Label.Should().Be("720p");
    }
}
