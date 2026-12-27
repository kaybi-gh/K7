using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7MenuTests
{
    [Test]
    public void Render_ShouldNotHaveFocusOutHandler()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7Menu>(p => p.Add(m => m.ActivatorContent, "Test"));

        var dropdown = cut.Find(".k7-menu-dropdown");
        dropdown.HasAttribute("onfocusout").Should().BeFalse();
    }

    [Test]
    public async Task Toggle_ShouldCallPushLayer_WhenOpened()
    {
        using var ctx = CreateContext();
        var spatialNav = ctx.Services.GetRequiredService<ISpatialNavService>();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Menu>(p => p.Add(m => m.ActivatorContent, "Test"));

        var button = cut.Find(".k7-menu-activator-inner");
        await cut.InvokeAsync(async () =>
        {
            button.Click();
            await cut.WaitForStateAsync(() => cut.Find(".k7-menu--open") is not null);
        });

        await spatialNav.Received(1).PushLayerAsync(
            Arg.Any<Microsoft.AspNetCore.Components.ElementReference>(),
            "popover",
            Arg.Any<SpatialNavLayerOptions>());
    }

    [Test]
    public async Task Render_ShouldShowHeader_WhenTitleIsSet()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7Menu>(p => p
            .Add(m => m.ActivatorContent, "Open")
            .Add(m => m.Title, "Actions on Movie")
            .Add(m => m.Open, true));

        cut.Find(".k7-menu-header").TextContent.Trim().Should().Be("Actions on Movie");
    }

    [TestCase(false, 0)]
    [TestCase(true, 1)]
    public void Render_ShouldKeepTheContentOutOfThePage_WhenLazyAndClosed(bool open, int expected)
    {
        using var ctx = CreateContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Menu>(p => p
            .Add(m => m.ActivatorContent, "Open")
            .Add(m => m.Title, "Actions")
            .Add(m => m.Lazy, true)
            .Add(m => m.Open, open)
            .AddChildContent("<p class=\"content\">Delete</p>"));

        cut.FindAll(".content").Should().HaveCount(expected);
        cut.FindAll(".k7-menu-header").Should().HaveCount(expected);
    }

    [Test]
    public async Task Open_ShouldPositionDropdownOnce_WhenRerenderedWhileOpen()
    {
        using var ctx = CreateContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Menu>(p => p.Add(m => m.ActivatorContent, "Test"));
        var button = cut.Find(".k7-menu-activator-inner");

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForStateAsync(() => cut.Find(".k7-menu--open") is not null);
        await cut.WaitForAssertionAsync(() =>
            ctx.JSInterop.Invocations
                .Count(i => i.Identifier == "K7.placeMenuDropdown")
                .Should().Be(1));

        cut.Render();

        ctx.JSInterop.Invocations
            .Count(i => i.Identifier == "K7.placeMenuDropdown")
            .Should().Be(1);
    }

    [Test]
    public async Task Toggle_ShouldPositionDropdownAgain_WhenReopened()
    {
        using var ctx = CreateContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Menu>(p => p.Add(m => m.ActivatorContent, "Test"));
        var button = cut.Find(".k7-menu-activator-inner");

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForAssertionAsync(() =>
            ctx.JSInterop.Invocations
                .Count(i => i.Identifier == "K7.placeMenuDropdown")
                .Should().Be(1));

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForStateAsync(() => !cut.Find(".k7-menu").ClassList.Contains("k7-menu--open"));

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForAssertionAsync(() =>
            ctx.JSInterop.Invocations
                .Count(i => i.Identifier == "K7.placeMenuDropdown")
                .Should().Be(2));
        cut.Find(".k7-menu-dropdown").ClassList.Should().Contain("k7-menu-dropdown--placed");
    }

    [Test]
    public async Task Toggle_ShouldCallPopLayer_WhenClosed()
    {
        using var ctx = CreateContext();
        var spatialNav = ctx.Services.GetRequiredService<ISpatialNavService>();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Menu>(p => p.Add(m => m.ActivatorContent, "Test"));

        var button = cut.Find(".k7-menu-activator-inner");
        await cut.InvokeAsync(() => button.Click());
        await cut.InvokeAsync(() => button.Click());

        await spatialNav.Received(1).PopLayerAsync(
            Arg.Any<Microsoft.AspNetCore.Components.ElementReference>());
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        return ctx;
    }
}
