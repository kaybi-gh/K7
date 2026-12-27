using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class BrowseViewTests
{
    [Test]
    public async Task OnViewportChanged_ShouldPreferGridOverTable_OnMobile()
    {
        // Arrange
        using var ctx = CreateContext();
        var items = new List<string> { "alpha", "beta" };

        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, items)
            .Add(x => x.DefaultMode, BrowseViewMode.Table)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder =>
                builder.AddContent(0, $"grid-{item}")))
            .Add(x => x.TableContent, builder =>
                builder.AddMarkupContent(0, "<div class=\"browse-table-marker\">table</div>")));

        // Act
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(true));

        // Assert - grid becomes the active surface; table stays mounted but inert
        // so Virtualize is not destroyed on the next desktop switch.
        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("grid-alpha");
            cut.Markup.Should().Contain("browse-view-surface is-active");
            var active = cut.Find(".browse-view-surface.is-active");
            active.TextContent.Should().Contain("grid-alpha");
            cut.Find(".browse-view-surface.is-inactive .browse-table-marker").Should().NotBeNull();
            cut.Find(".browse-view-surface.is-inactive").HasAttribute("inert").Should().BeTrue();
        });
    }

    [Test]
    public void Render_ShouldKeepGridAndTableMounted_OnDesktop()
    {
        using var ctx = CreateContext();
        var items = new List<string> { "alpha" };

        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, items)
            .Add(x => x.DefaultMode, BrowseViewMode.Grid)
            .Add(x => x.DisableViewModePersistence, true)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder =>
                builder.AddContent(0, $"grid-{item}")))
            .Add(x => x.TableContent, builder =>
                builder.AddMarkupContent(0, "<div class=\"browse-table-marker\">table</div>")));

        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".browse-view-surface").Count.Should().Be(2);
            cut.Find(".browse-view-surface.is-active").TextContent.Should().Contain("grid-alpha");
            cut.Find(".browse-view-surface.is-inactive .browse-table-marker").Should().NotBeNull();
        });
    }

    [Test]
    public void Render_ShouldMarkTheBrowseView_WhenAJumpIndexIsShown()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, new List<string> { "alpha" })
            .Add(x => x.DefaultMode, BrowseViewMode.Grid)
            .Add(x => x.DisableViewModePersistence, true)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.JumpIndexLabels, new List<string> { "A", "B" })
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder =>
                builder.AddContent(0, $"grid-{item}"))));

        cut.Find(".browse-view").ClassList.Should().Contain("browse-view--jump-index");
        cut.FindAll(".k7-jump-index").Should().HaveCount(1);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task JumpIndex_ShouldFollowTheTable_OnlyWhenItCanScroll(bool canScroll)
    {
        // Arrange
        using var ctx = CreateContext(isMobile: false);
        var asked = new List<int>();

        // Act
        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, new List<string> { "alpha", "beta" })
            .Add(x => x.DefaultMode, BrowseViewMode.Table)
            .Add(x => x.DisableViewModePersistence, true)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.JumpIndexLabels, new List<string> { "A", "B" })
            .Add(x => x.ScrollTableTo, canScroll ? index => { asked.Add(index); return Task.CompletedTask; }
        : null)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder => builder.AddContent(0, item)))
            .Add(x => x.TableContent, builder => builder.AddMarkupContent(0, "<div>table</div>")));
        await cut.InvokeAsync(() => cut.Instance.ScrollToItemIndex(1));

        // Assert
        cut.FindAll(".k7-jump-index").Should().HaveCount(canScroll ? 1 : 0);
        asked.Should().Equal(canScroll ? [1] : []);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OptionsContent_ShouldStandInAMenu_OnEveryDevice(bool isMobile)
    {
        // Arrange
        using var ctx = CreateContext(isMobile: isMobile);
        var shared = false;

        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, new List<string> { "alpha" })
            .Add(x => x.MobileMenuEnabled, true)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder => builder.AddContent(0, item)))
            .Add(x => x.OptionsContent, builder =>
            {
                builder.OpenComponent<K7MenuItem>(0);
                builder.AddAttribute(1, nameof(K7MenuItem.Checked), (bool?)shared);
                builder.AddAttribute(2, nameof(K7MenuItem.OnClick), EventCallback.Factory.Create(this, () => shared = true));
                builder.CloseComponent();
            }));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(isMobile));

        // Act
        var option = cut.Find(".browse-view-more [role=menuitemcheckbox]");
        option.GetAttribute("aria-checked").Should().Be("false");
        option.Click();

        // Assert
        shared.Should().BeTrue();
        cut.FindAll(".browse-view-more").Should().ContainSingle();
    }

    [Test]
    public void Render_ShouldNotMarkTheBrowseView_WhenThereIsNoJumpIndex()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, new List<string> { "alpha" })
            .Add(x => x.DefaultMode, BrowseViewMode.Grid)
            .Add(x => x.DisableViewModePersistence, true)
            .Add(x => x.GridItemAspectRatio, (float?)null)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder =>
                builder.AddContent(0, $"grid-{item}"))));

        cut.Find(".browse-view").ClassList.Should().NotContain("browse-view--jump-index");
    }

    [Test]
    public async Task PictureChoice_ShouldKeepTheWidePictures_WhenComingBackFromTheList()
    {
        // Arrange
        using var ctx = CreateContext(isMobile: false);
        var modes = new List<BrowseViewMode>();
        var cut = RenderVideos(ctx, BrowseViewMode.Grid, modes.Add);
        cut.WaitForAssertion(() => cut.FindComponents<K7ButtonGroup<bool>>().Should().HaveCount(1));
        var views = cut.FindComponent<K7ButtonGroup<BrowseViewMode>>();
        views.Instance.Options.Select(o => o.Value).Should().Equal(BrowseViewMode.Grid, BrowseViewMode.List);

        // Act
        await cut.InvokeAsync(() => cut.FindComponent<K7ButtonGroup<bool>>().Instance.ValueChanged.InvokeAsync(true));
        views.Instance.Value.Should().Be(BrowseViewMode.Grid);
        await cut.InvokeAsync(() => views.Instance.ValueChanged.InvokeAsync(BrowseViewMode.List));
        cut.FindComponents<K7ButtonGroup<bool>>().Should().BeEmpty();
        await cut.InvokeAsync(() => views.Instance.ValueChanged.InvokeAsync(BrowseViewMode.Grid));

        // Assert
        modes.Should().Equal(BrowseViewMode.Gallery, BrowseViewMode.List, BrowseViewMode.Gallery);
        cut.FindAll(".browse-view-surface--gallery.is-active").Should().HaveCount(1);
    }

    [Test]
    public void Render_ShouldShowThePosters_WhenWidePicturesAreSavedButNotAvailable()
    {
        using var ctx = CreateContext(isMobile: false);

        var cut = RenderVideos(ctx, BrowseViewMode.Gallery, _ => { }, withWidePictures: false);

        cut.WaitForAssertion(() => cut.FindAll(".browse-view-surface.is-active").Should().HaveCount(1));
        cut.FindAll(".browse-view-surface--gallery").Should().BeEmpty();
        cut.FindComponents<K7ButtonGroup<bool>>().Should().BeEmpty();
        cut.FindComponent<K7ButtonGroup<BrowseViewMode>>().Instance.Value.Should().Be(BrowseViewMode.Grid);
    }

    private static IRenderedComponent<BrowseView<string>> RenderVideos(
        BunitContext ctx, BrowseViewMode mode, Action<BrowseViewMode> onChanged, bool withWidePictures = true) =>
        ctx.Render<BrowseView<string>>(p => p
            .Add(x => x.Items, new List<string> { "alpha" })
            .Add(x => x.DefaultMode, mode)
            .Add(x => x.ViewModeChanged, onChanged)
            .Add(x => x.GridTemplate, item => (RenderFragment)(builder => builder.AddContent(0, $"poster-{item}")))
            .Add(x => x.GalleryTemplate, withWidePictures
                ? item => builder => builder.AddContent(0, $"wide-{item}")
                : null)
            .Add(x => x.ListTemplate, item => (RenderFragment)(builder => builder.AddContent(0, $"line-{item}"))));

    private static BunitContext CreateContext(bool isMobile = true)
    {
        var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var module = ctx.JSInterop.SetupModule("./_content/K7.Clients.Shared.UI/js/browseView.js");
        module.Setup<bool>("observeViewport").SetResult(isMobile);
        module.SetupVoid("disposeViewport");
        module.SetupVoid("disposeSentinel");
        module.SetupVoid("saveSettings");

        return ctx;
    }
}
