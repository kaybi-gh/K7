using Bunit.TestDoubles;
using K7.Clients.Shared.Interfaces;
using K7.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Explore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace K7.Clients.ComponentTests.Components.Explore;

[TestFixture]
public class ExploreTvHeroPanelTests
{
    [Test]
    public async Task SetFallbackItem_ShouldWait_UntilTheFirstShelfAnswers()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<ExploreTvHeroPanel>();

        await cut.InvokeAsync(() => cut.Instance.SetFallbackItem(Card("Second shelf")));
        ShownTitle(cut).Should().BeNull();

        await cut.InvokeAsync(() => cut.Instance.TrySetInitialItem(Card("First shelf")));
        ShownTitle(cut).Should().Be("First shelf");
    }

    [Test]
    public async Task NotifyFirstShelfEmpty_ShouldShowTheFallback()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<ExploreTvHeroPanel>();

        await cut.InvokeAsync(() => cut.Instance.SetFallbackItem(Card("Second shelf")));
        await cut.InvokeAsync(() => cut.Instance.NotifyFirstShelfEmpty());

        ShownTitle(cut).Should().Be("Second shelf");
    }

    [Test]
    public async Task SetFallbackItem_ShouldShowAtOnce_WhenTheFirstShelfIsEmpty()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<ExploreTvHeroPanel>();

        await cut.InvokeAsync(() => cut.Instance.NotifyFirstShelfEmpty());
        await cut.InvokeAsync(() => cut.Instance.SetFallbackItem(Card("Second shelf")));

        ShownTitle(cut).Should().Be("Second shelf");
    }

    private static string? ShownTitle(IRenderedComponent<ExploreTvHeroPanel> cut) =>
        cut.FindComponent<Stub<HomeTvHero>>().Instance.Parameters.Get(h => h.Model)?.Title;

    // Not a server id: the panel does not ask for its details.
    private static MediaCardViewModel Card(string title) => new() { Id = title, Title = title };

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.ComponentFactories.AddStub<HomeTvHero>();
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        return ctx;
    }
}
