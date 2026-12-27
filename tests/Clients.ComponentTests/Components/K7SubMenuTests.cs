using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7SubMenuTests
{
    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        return ctx;
    }

    [Test]
    public void Panel_ShouldOpen_AndGoBackToItsLine()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<K7SubMenu>(p => p
            .Add(m => m.Title, "Add to")
            .AddChildContent("<span class=\"inside\">a playlist</span>"));
        cut.FindAll(".inside").Should().BeEmpty();

        cut.Find(".k7-menu-item--sub").Click();

        cut.Find(".k7-menu-panel .inside").TextContent.Should().Be("a playlist");
        cut.Find(".k7-menu-back-title").TextContent.Trim().Should().Be("Add to");

        cut.Find(".k7-menu-back").Click();

        cut.FindAll(".k7-menu-panel").Should().BeEmpty();
        cut.FindAll(".k7-menu-item--sub").Should().ContainSingle();
    }

    [Test]
    public void Panel_ShouldClose_WhenItsLineIsClickedAgain()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<K7SubMenu>(p => p
            .Add(m => m.Title, "Add to")
            .AddChildContent("<span class=\"inside\">a playlist</span>"));

        cut.Find(".k7-menu-item--sub").Click();
        cut.Find(".k7-menu-item--sub").Click();

        cut.FindAll(".k7-menu-panel").Should().BeEmpty();
    }

    [Test]
    public void Panel_ShouldClose_WhenAnotherOneOpens()
    {
        using var ctx = CreateContext();
        var cut = RenderMenu(ctx);

        cut.FindAll(".k7-menu-item--sub")[0].Click();
        cut.FindAll(".k7-menu-item--sub")[1].Click();

        cut.FindAll(".k7-menu-panel").Should().ContainSingle()
            .Which.GetAttribute("aria-label").Should().Be("More");
    }

    [Test]
    public void Menu_ShouldLeaveInOneCall_WhenItCloses()
    {
        using var ctx = CreateContext();
        var cut = RenderMenu(ctx);
        cut.Find(".k7-menu-activator-inner").Click();

        cut.Find(".k7-backdrop").Click();

        cut.WaitForAssertion(() => cut.FindAll(".k7-menu--open").Should().BeEmpty());
        ctx.JSInterop.VerifyInvoke("K7.closeMenuDropdown");
        ctx.JSInterop.Invocations["K7.detachMobileMenu"].Should().BeEmpty();
    }

    private static IRenderedComponent<K7Menu> RenderMenu(BunitContext ctx) =>
        ctx.Render<K7Menu>(p => p
            .Add(m => m.ActivatorContent, "<span>open</span>")
            .Add(m => m.ChildContent, builder =>
            {
                var titles = new[] { "Add to", "More" };
                for (var i = 0; i < titles.Length; i++)
                {
                    builder.OpenComponent<K7SubMenu>(i * 2);
                    builder.AddAttribute((i * 2) + 1, nameof(K7SubMenu.Title), titles[i]);
                    builder.CloseComponent();
                }
            }));

    [Test]
    public void Rating_ShouldReadOnTheLine()
    {
        using var ctx = CreateContext();
        ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());

        var rated = ctx.Render<MediaRatingMenu>(p => p.Add(m => m.MediaId, Guid.NewGuid()).Add(m => m.Value, 8));
        var unrated = ctx.Render<MediaRatingMenu>(p => p.Add(m => m.MediaId, Guid.NewGuid()));

        rated.Find(".k7-menu-item-stars").TextContent.Trim().Should().Be("4");
        unrated.FindAll(".k7-menu-item-stars").Should().BeEmpty();
    }
}
