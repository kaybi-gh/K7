using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PictureInPictureAspectTests
{
    [Test]
    public void GetRatio_ShouldUseSixteenByNine_WhenSizeUnknown()
    {
        PictureInPictureAspect.GetRatio(0, 0, out var width, out var height);

        ((double)width / height).Should().BeApproximately(16d / 9d, 0.01);
    }

    [Test]
    public void GetRatio_ShouldKeepWidescreen_WhenInsideLimits()
    {
        PictureInPictureAspect.GetRatio(1920, 1080, out var width, out var height);

        ((double)width / height).Should().BeApproximately(16d / 9d, 0.01);
    }

    [Test]
    public void GetRatio_ShouldClamp_WhenTallerThanThePlatformLimit()
    {
        PictureInPictureAspect.GetRatio(100, 1000, out var width, out var height);

        ((double)width / height).Should().BeApproximately(PictureInPictureAspect.Min, 0.001);
    }

    [Test]
    public void GetRatio_ShouldClamp_WhenWiderThanThePlatformLimit()
    {
        PictureInPictureAspect.GetRatio(1920, 800, out var width, out var height);

        ((double)width / height).Should().BeApproximately(PictureInPictureAspect.Max, 0.001);
    }
}
