using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class WaveformBarTests
{
    [Test]
    public void MaskStyle_ShouldDrawEveryLine_WhateverTheNumberOfPeaks()
    {
        foreach (var peaks in (float[][])[[0.4f], [0.1f, 0.8f, 0.3f], new float[1000]])
        {
            var style = WaveformBar.MaskStyle(peaks, AudioWaveformStyle.Lines);

            style.Should().StartWith("-webkit-mask-image: url(").And.Contain(" mask-image: url(");
            Uri.UnescapeDataString(style).Split(" V").Length.Should().BeGreaterThan(WaveformBar.LineCount);
        }
    }

    [Test]
    public void MaskStyle_ShouldDrawOneClosedShape_WhenSolid()
    {
        var svg = Uri.UnescapeDataString(WaveformBar.MaskStyle([0.1f, 0.8f, 0.3f], AudioWaveformStyle.Solid));

        svg.Should().Contain(" Z'").And.Contain("fill='white'").And.NotContain(" V");
    }
}
