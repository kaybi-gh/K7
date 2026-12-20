using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class HdmiBitstreamCodecsTests
{
    [Test]
    public void Union_ShouldAddTrueHdAndDts_WhenProbeReportsThem()
    {
        var merged = HdmiBitstreamCodecs.Union(["aac", "eac3"], ["TRUEHD", "dts"]);

        merged.Should().Contain("aac");
        merged.Should().Contain("eac3");
        merged.Should().Contain(HdmiBitstreamCodecs.TrueHd);
        merged.Should().Contain(HdmiBitstreamCodecs.Dts);
    }

    [Test]
    public void Union_ShouldAddAc3AndEac3_WhenProbeReportsThem()
    {
        var merged = HdmiBitstreamCodecs.Union(["aac"], ["AC3", "eac3"]);

        merged.Should().BeEquivalentTo(["aac", "ac3", "eac3"]);
    }

    [Test]
    public void Union_ShouldKeepDecoderCodecs_WhenProbeIsEmpty()
    {
        var merged = HdmiBitstreamCodecs.Union(["aac", "ac3"], []);

        merged.Should().BeEquivalentTo(["aac", "ac3"]);
    }

    [Test]
    public void Union_ShouldIgnoreOtherProbeCodecs()
    {
        var merged = HdmiBitstreamCodecs.Union(["aac"], ["mlp", "opus"]);

        merged.Should().BeEquivalentTo(["aac"]);
    }

    [Test]
    public void Union_ShouldNotDuplicate_WhenDecoderAlreadyListsDts()
    {
        var merged = HdmiBitstreamCodecs.Union(["dts", "aac"], ["dts", "truehd"]);

        merged.Count(codec => codec.Equals("dts", StringComparison.OrdinalIgnoreCase)).Should().Be(1);
        merged.Should().Contain(HdmiBitstreamCodecs.TrueHd);
    }
}
