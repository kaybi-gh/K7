using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MediaPageBackdropTests
{
    private const string ModulePath = "./_content/K7.Clients.Shared.UI/js/mediaPageBackdrop.js";

    [Test]
    public void ParentRerender_ShouldNotPickHeroUrlsAgain_WhenUrlsAreUnchanged()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var module = SetupModule(ctx);

        var cut = ctx.Render<MediaPageBackdrop>(p => p
            .Add(x => x.ImageUrl, "https://img.test/a.jpg")
            .Add(x => x.ScrollFadeEnabled, false));
        cut.WaitForAssertion(() => ImageSrc(cut).Should().Be("https://img.test/a.jpg"));
        var afterFirstRender = PickCount(module);

        cut.Render(p => p.Add(x => x.ImageUrl, "https://img.test/a.jpg"));
        cut.Render(p => p.Add(x => x.ImageUrl, "https://img.test/a.jpg"));

        PickCount(module).Should().Be(afterFirstRender);
    }

    [Test]
    public void ParentRerender_ShouldPickHeroUrlsAgain_WhenImageUrlChanges()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        SetupModule(ctx);

        var cut = ctx.Render<MediaPageBackdrop>(p => p
            .Add(x => x.ImageUrl, "https://img.test/a.jpg")
            .Add(x => x.ScrollFadeEnabled, false));
        cut.WaitForAssertion(() => ImageSrc(cut).Should().Be("https://img.test/a.jpg"));

        cut.Render(p => p.Add(x => x.ImageUrl, "https://img.test/b.jpg"));

        cut.WaitForAssertion(() => ImageSrc(cut).Should().Be("https://img.test/b.jpg"));
    }

    [Test]
    public void FirstRender_ShouldShowTheImage_WhenTheScriptHasNotAnswered()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.JSInterop.SetupModule(ModulePath).Setup<int>("viewportPictureWidth");

        var cut = ctx.Render<MediaPageBackdrop>(p => p
            .Add(x => x.ImageUrl, "https://img.test/a.jpg")
            .Add(x => x.ScrollFadeEnabled, false));

        ImageSrc(cut).Should().Be("https://img.test/a.jpg");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FirstRender_ShouldSkipTheFade_OnlyWhenTheImageWasAlreadyOnScreen(bool known)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        SetupModule(ctx);
        var url = $"https://img.test/{Guid.NewGuid():N}.jpg";
        if (known)
            MediaBackdropMemory.Remember(Guid.NewGuid().ToString(), url);

        var cut = ctx.Render<MediaPageBackdrop>(p => p
            .Add(x => x.ImageUrl, url)
            .Add(x => x.ScrollFadeEnabled, false));

        cut.FindAll(".media-page-backdrop__image--known").Should().HaveCount(known ? 1 : 0);
    }

    [TestCase(true, "sync")]
    [TestCase(false, "async")]
    public void FirstRender_ShouldNotWaitForTheDecode_OnlyWhenTheHomeHeroShowsTheImage(bool onScreen, string decoding)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        SetupModule(ctx);
        var url = $"https://img.test/{Guid.NewGuid():N}.jpg";
        MediaBackdropMemory.SetOnScreen(onScreen ? url : null);

        var cut = ctx.Render<MediaPageBackdrop>(p => p
            .Add(x => x.ImageUrl, url)
            .Add(x => x.ScrollFadeEnabled, false));

        cut.FindAll(".media-page-backdrop__image--on-screen").Should().HaveCount(onScreen ? 1 : 0);
        cut.Find(".media-page-backdrop__image").GetAttribute("decoding").Should().Be(decoding);
    }

    [TestCase(1920, "https://img.test/capped.jpg")]
    [TestCase(3840, "https://img.test/full.jpg")]
    public void PickHeroImageUrl_ShouldUseFullImage_WhenViewportIsWiderThanBudget(int width, string expected)
    {
        MediaPageBackdrop.PickHeroImageUrl("https://img.test/capped.jpg", "https://img.test/full.jpg", width)
            .Should().Be(expected);
    }

    private static BunitJSModuleInterop SetupModule(BunitContext ctx)
    {
        var module = ctx.JSInterop.SetupModule(ModulePath);
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<int>("viewportPictureWidth").SetResult(1920);
        return module;
    }

    private static string? ImageSrc(IRenderedComponent<MediaPageBackdrop> cut) =>
        cut.FindAll(".media-page-backdrop__image").FirstOrDefault()?.GetAttribute("src");

    private static int PickCount(BunitJSModuleInterop module) =>
        module.Invocations["viewportPictureWidth"].Count;
}
