using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class WaveformRingTests
{
    // A 200 x 200 ring whose top left corner is at (100, 50): its center is (200, 150).
    [TestCase(200, 240, 0.5)]
    [TestCase(290, 150, 0.22727)]
    [TestCase(210, 60, 0.0)]
    [TestCase(190, 60, 1.0)]
    public void FractionAt_ShouldRunClockwise_AndTakeTheNearestEndInTheOpening(double x, double y, double expected)
    {
        WaveformRing.FractionAt(x, y, 100, 50, 200, 200).Should().BeApproximately(expected, 0.001);
    }

    [TestCase(0, 15)]
    [TestCase(0.5, 180)]
    [TestCase(1, 345)]
    public void AngleAt_ShouldRunFromOneEndOfTheOpeningToTheOther(double fraction, double expected)
    {
        WaveformRing.AngleAt(fraction).Should().BeApproximately(expected, 0.001);
    }

    [Test]
    public void BarLevel_ShouldTakeTheLoudestPeakOfItsSlice()
    {
        var peaks = new float[WaveformRing.BarCount * 2];
        peaks[0] = 0.2f;
        peaks[1] = 0.9f;
        peaks[2] = 0.4f;

        WaveformRing.BarLevel(peaks, 0).Should().BeApproximately(0.9, 0.0001);
        WaveformRing.BarLevel(peaks, 1).Should().BeApproximately(0.4, 0.0001);
    }

    [Test]
    public void BarLevel_ShouldStillReadEveryBar_WhenThereAreFewerPeaksThanBars()
    {
        float[] peaks = [0.5f, 1f];

        WaveformRing.BarLevel(peaks, 0).Should().BeApproximately(0.5, 0.0001);
        WaveformRing.BarLevel(peaks, WaveformRing.BarCount - 1).Should().BeApproximately(1, 0.0001);
    }

    [Test]
    public void BarLevel_ShouldBeFlat_WhenTheTrackHasNoPeaks()
    {
        WaveformRing.BarLevel(null, 12).Should().Be(0);
        WaveformRing.BarLevel([], 12).Should().Be(0);
    }

    [TestCase(30, true, 30)]
    [TestCase(599, true, 30)]
    [TestCase(600, true, 35)]
    [TestCase(3600, true, 38)]
    [TestCase(599, false, 37)]
    [TestCase(600, false, 43)]
    [TestCase(3600, false, 46)]
    public void OpeningFor_ShouldGrowWithTheDigitsOfTheTimes(double duration, bool plain, double expected)
    {
        WaveformRing.OpeningFor(duration, plain).Should().Be(expected);
    }

    [Test]
    public void PlainArcs_ShouldTouchEachOther_WhenThePositionIsNotBeingChanged()
    {
        var (played, rest) = WaveformRing.PlainArcs(0.5, open: false);

        played.Should().EndWith("100.00,197.50");
        rest.Should().StartWith("M100.00,197.50");
    }

    [Test]
    public void MaskStyle_ShouldDrawOneClosedShape_WhenSolid()
    {
        var svg = Uri.UnescapeDataString(WaveformRing.MaskStyle([0.1f, 0.8f, 0.3f], AudioWaveformStyle.Solid));

        svg.Should().Contain("d='M").And.Contain(" Z'").And.Contain("fill='white'");
        svg.Split(" L").Length.Should().BeGreaterThan(WaveformRing.BarCount);
    }

    [Test]
    public void PlainArcs_ShouldOpenAroundTheHandle_WhenThePositionIsBeingChanged()
    {
        var (played, rest) = WaveformRing.PlainArcs(0.5, open: true);

        played.Should().NotEndWith("100.00,197.50");
        rest.Should().NotStartWith("M100.00,197.50");
    }

    [TestCase(0, true, false)]
    [TestCase(1, false, true)]
    public void PlainArcs_ShouldDrawOnePart_AtTheEndsOfTheTrack(double position, bool noPlayed, bool noRest)
    {
        var (played, rest) = WaveformRing.PlainArcs(position, open: false);

        (played.Length == 0).Should().Be(noPlayed);
        (rest.Length == 0).Should().Be(noRest);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OutlinePath_ShouldBeOneClosedShape_AndNotAFullTurn(bool plain)
    {
        var path = WaveformRing.OutlinePath(plain);

        path.Should().StartWith("M").And.EndWith(" Z");
        path.Split(" A").Length.Should().Be(7, "two long arcs and four rounded corners");
    }

    [TestCase(false, 7, 82.2)]
    [TestCase(false, 5.5, 82.2)]
    [TestCase(true, 7, 94.98)]
    [TestCase(true, 5.5, 95.52)]
    public void TimesRadius_ShouldCarryOnTheRing(bool plain, double fontSize, double expected)
    {
        // On the baseline of the waveform, or centered on the plain line (97.5).
        WaveformRing.TimesRadius(plain, fontSize).Should().BeApproximately(expected, 0.001);
    }

    [Test]
    public void OpeningPath_ShouldStayInTheOpening_FromLeftToRight()
    {
        WaveformRing.OpeningPath(100).Should().Be("M74.12,3.41 A100,100 0 0 1 125.88,3.41");
    }

    [Test]
    public void MaskStyle_ShouldDrawOneBarPerSlot_WithOrWithoutPeaks()
    {
        foreach (var peaks in (float[]?[])[null, [0.1f, 0.8f, 0.3f]])
        {
            var style = WaveformRing.MaskStyle(peaks);
            var svg = Uri.UnescapeDataString(style);

            style.Should().StartWith("-webkit-mask-image: url(").And.Contain(" mask-image: url(");
            svg.Split("M").Length.Should().BeGreaterThanOrEqualTo(WaveformRing.BarCount);
        }
    }
}
