using K7.Clients.Shared.UI.Components;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7ImageTests
{
    [Test]
    public void Render_ShouldPlaceTheCssSpinnerAfterTheImage_WhenLoadingModeIsCss()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());

        var cut = ctx.Render<K7Image>(p => p
            .Add(c => c.Src, "https://example.com/poster.jpg")
            .Add(c => c.LoadingMode, K7ImageLoadingMode.Css));

        // The CSS hides the spinner with ".k7-img--loaded ~ .k7-img-loading", not :has().
        var wrap = cut.Find(".k7-img-wrap");
        wrap.Children.Select(child => child.LocalName).Should().Equal("img", "div");
        wrap.Children[1].ClassList.Should().Contain("k7-img-loading");
        wrap.Children[0].GetAttribute("onload").Should().Contain("k7-img--loaded");
    }
}
