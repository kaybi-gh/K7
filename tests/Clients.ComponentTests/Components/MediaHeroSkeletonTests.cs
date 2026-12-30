using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MediaHeroSkeletonTests
{
    [Test]
    public void Render_ShouldUseDefaultLayoutClass_WhenNoLayoutFlag()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p.Add(c => c.ShowCast, false));

        cut.Find(".media-hero-skeleton").ClassList.Should().NotContain("media-hero-skeleton--detail");
        cut.Find(".media-hero-skeleton").ClassList.Should().NotContain("media-hero-skeleton--portrait");
        cut.Find(".media-hero-skeleton").ClassList.Should().NotContain("media-hero-skeleton--season");
        cut.FindAll(".media-hero-skeleton__play").Should().ContainSingle();
    }

    [Test]
    public void Render_ShouldUseDetailLayoutClass_WhenDetailLayout()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p
            .Add(c => c.DetailLayout, true)
            .Add(c => c.ShowCast, false));

        cut.Find(".media-hero-skeleton").ClassList.Should().Contain("media-hero-skeleton--detail");
        cut.FindAll(".media-hero-skeleton__play").Should().ContainSingle();
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(4)]
    public void Render_ShouldHoldOneLinePerSynopsisLine_WhenDetailLayout(int lines)
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p
            .Add(c => c.DetailLayout, true)
            .Add(c => c.OverviewLines, lines)
            .Add(c => c.ShowCast, false));

        cut.FindAll(".media-hero-skeleton__text-line").Should().HaveCount(lines);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Render_ShouldKeepTheBlockUnderTheHero_WhenNoRowIsShown(bool detailLayout)
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p
            .Add(c => c.DetailLayout, detailLayout)
            .Add(c => c.ShowCast, false));

        cut.FindAll(".media-hero-main + .media-hero-skeleton__below").Should().ContainSingle();
    }

    [TestCase(true, 1)]
    [TestCase(false, 0)]
    public void Render_ShouldHoldTheRoomOfTheSeasons_WhenShowSeasons(bool showSeasons, int expected)
    {
        using var ctx = new BunitContext();
        ctx.ComponentFactories.AddStub<Carousel>();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p
            .Add(c => c.DetailLayout, true)
            .Add(c => c.ShowSeasons, showSeasons)
            .Add(c => c.ShowCast, false));

        cut.FindAll(".media-hero-main .media-hero-skeleton__seasons").Should().HaveCount(expected);
    }

    [Test]
    public void Render_ShouldUseSeasonTvLayout_WhenSeasonTvLayout()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p.Add(c => c.SeasonTvLayout, true));

        cut.Find(".media-hero-skeleton").ClassList.Should().Contain("media-hero-skeleton--season-tv");
        cut.FindAll(".media-hero-skeleton__text-line").Should().HaveCount(3);
        cut.FindAll(".media-hero-skeleton__play").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldUsePortraitLayout_WhenPortraitLayout()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<MediaHeroSkeleton>(p => p
            .Add(c => c.PortraitLayout, true)
            .Add(c => c.ShowCast, false));

        cut.Find(".media-hero-skeleton").ClassList.Should().Contain("media-hero-skeleton--portrait");
        cut.FindAll(".media-hero-skeleton__name").Should().ContainSingle();
        cut.FindAll(".media-hero-skeleton__play").Should().BeEmpty();
    }
}
