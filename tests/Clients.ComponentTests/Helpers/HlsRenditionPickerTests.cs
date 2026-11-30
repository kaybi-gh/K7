using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;

namespace K7.Clients.ComponentTests.Helpers;

public class HlsRenditionPickerTests
{
    private static readonly HlsVideoTrackChoice[] Tracks =
    [
        new(720, 3_500_000),
        new(1080, 6_000_000),
        new(1080, 12_000_000)
    ];

    [Test]
    public void PickIndex_ShouldReturnNegative_WhenQualityIsAuto()
    {
        var auto = new VideoQualityOption { Label = "Auto", Height = 0, IsAuto = true };

        HlsRenditionPicker.PickIndex(Tracks, auto).Should().Be(-1);
    }

    [Test]
    public void PickIndex_ShouldPreferTheHigherBitrate_WhenOriginalSharesTheEncodeHeight()
    {
        var original = new VideoQualityOption { Label = "Original (1080p)", Height = 1080, IsOriginal = true };

        HlsRenditionPicker.PickIndex(Tracks, original).Should().Be(2);
    }

    [Test]
    public void PickIndex_ShouldPreferTheLowerBitrate_WhenTheEncodeRungSharesTheHeight()
    {
        var encode = new VideoQualityOption { Label = "1080p", Height = 1080 };

        HlsRenditionPicker.PickIndex(Tracks, encode).Should().Be(1);
    }
}
