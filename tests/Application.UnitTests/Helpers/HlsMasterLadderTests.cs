using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Helpers;

public class HlsMasterLadderTests
{
    private static readonly VideoResolution Source1080 = Constants.VideoQualities[VideoResolutionIdentifier._1080p];

    [Test]
    public void IsAll_ShouldAcceptOnlyTheAllToken()
    {
        HlsMasterLadder.IsAll("all").Should().BeTrue();
        HlsMasterLadder.IsAll("ALL").Should().BeTrue();
        HlsMasterLadder.IsAll(null).Should().BeFalse();
        HlsMasterLadder.IsAll("720p").Should().BeFalse();
    }

    [Test]
    public void Build_ShouldListRemuxThenEncodesAtOrBelowSource_WhenCopyIsAllowed()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 8_000_000, allowRemux: true, maxEncodeHeight: null);

        rungs[0].IsRemux.Should().BeTrue();
        rungs[0].QualityName.Should().Be("original");
        rungs[0].Bandwidth.Should().BeGreaterThan(Constants.VideoQualities[VideoResolutionIdentifier._1080p].MaxBitrate);
        rungs.Should().Contain(rung => rung.QualityName == "1080p" && !rung.IsRemux);
        rungs.Should().Contain(rung => rung.QualityName == "144p");
        rungs.Should().NotContain(rung => rung.QualityName == "2160p");
        rungs.Skip(1).Select(rung => rung.Height).Should().BeInDescendingOrder();
    }

    [Test]
    public void Build_ShouldRankRemuxAboveTheSameHeightEncode_WhenTheSourceBitrateIsLow()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 4_000_000, allowRemux: true, maxEncodeHeight: null);
        var remux = rungs.Single(rung => rung.IsRemux);
        var encode = rungs.Single(rung => rung.QualityName == "1080p");

        remux.Bandwidth.Should().BeGreaterThan(encode.Bandwidth);
        remux.AverageBandwidth.Should().BeGreaterThan(encode.AverageBandwidth);
    }

    [Test]
    public void Build_ShouldOmitRemux_WhenCopyIsNotAllowed()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 8_000_000, allowRemux: false, maxEncodeHeight: null);

        rungs.Should().NotContain(rung => rung.IsRemux);
        rungs[0].QualityName.Should().Be("1080p");
    }

    [Test]
    public void Build_ShouldCapEncodes_AndKeepRemux_WhenDisplayCapIsLower()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 8_000_000, allowRemux: true, maxEncodeHeight: 720);

        rungs.Should().Contain(rung => rung.IsRemux && rung.Height == 1080);
        rungs.Should().NotContain(rung => !rung.IsRemux && rung.Height > 720);
        rungs.Should().Contain(rung => rung.QualityName == "720p");
    }

    [Test]
    public void WithPreferredFirst_ShouldKeepNaivePlayersOnTheRequestedRung()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 8_000_000, allowRemux: true, maxEncodeHeight: null);

        var ordered = HlsMasterLadder.WithPreferredFirst(rungs, "720p");

        ordered[0].QualityName.Should().Be("720p");
        ordered.Should().HaveCount(rungs.Count);
        ordered.Select(rung => rung.QualityName).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void WithPreferredFirst_ShouldLeaveOriginalOrder_WhenPreferenceIsOriginalOrUnknown()
    {
        var rungs = HlsMasterLadder.Build(Source1080, sourceBitrate: 8_000_000, allowRemux: true, maxEncodeHeight: null);

        HlsMasterLadder.WithPreferredFirst(rungs, "original")[0].IsRemux.Should().BeTrue();
        HlsMasterLadder.WithPreferredFirst(rungs, "auto")[0].IsRemux.Should().BeTrue();
        HlsMasterLadder.WithPreferredFirst(rungs, "nope")[0].IsRemux.Should().BeTrue();
    }
}
