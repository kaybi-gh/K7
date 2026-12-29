using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7VirtualGridTests
{
    [Test]
    public void Render_ShouldNotShowSkeletons_WhenProviderWidthIsUnknown()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.ItemsProvider, _ => ValueTask.FromResult(new ItemsProviderResult<string>([], 0)))
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Find(".k7-virtual-grid").Should().NotBeNull();
        cut.FindAll(".media-card").Should().BeEmpty();
        cut.FindAll(".k7-skeleton").Should().BeEmpty();
        cut.FindAll(".k7-spinner").Should().BeEmpty();
        cut.Find(".k7-virtual-grid").GetAttribute("style").Should().Contain("--item-ratio: 2 / 3");
    }

    [Test]
    public async Task Render_ShouldShowTheShapeOfTheTiles_UntilTheProviderAnswers()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var answer = new TaskCompletionSource<ItemsProviderResult<string>>();

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.ItemsProvider, _ => new ValueTask<ItemsProviderResult<string>>(answer.Task))
            .Add<string>(c => c.ItemTemplate, item => item));
        var measured = cut.InvokeAsync(() => cut.Instance.OnContainerWidthChanged(1200, 700));

        cut.WaitForAssertion(() => cut.FindAll(".k7-virtual-grid-first-rows .k7-virtual-grid-placeholder-focus").Should().NotBeEmpty());

        answer.SetResult(new ItemsProviderResult<string>(["a"], 1));
        await measured;

        cut.WaitForAssertion(() => cut.FindAll(".k7-virtual-grid-first-rows").Should().BeEmpty());
    }

    [Test]
    public async Task Render_ShouldNotShowTheShapeOfTheTiles_WhenThereAreNoItems()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, new List<string>())
            .Add<string>(c => c.ItemTemplate, item => item));
        await cut.InvokeAsync(() => cut.Instance.OnContainerWidthChanged(1200, 700));

        cut.FindAll(".k7-virtual-grid-first-rows").Should().BeEmpty();
        cut.FindAll(".k7-list-skeleton").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldUseBackdropRatio_WhenPlaceholderVariantIsBackdrop()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.ItemsProvider, _ => ValueTask.FromResult(new ItemsProviderResult<string>([], 0)))
            .Add(c => c.PlaceholderVariant, MediaCardVariant.Backdrop)
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Find(".k7-virtual-grid").GetAttribute("style").Should().Contain("--item-ratio: 16 / 9");
    }

    [Test]
    public void Render_ShouldUseCoverRatio_WhenPlaceholderVariantIsCover()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.ItemsProvider, _ => ValueTask.FromResult(new ItemsProviderResult<string>([], 0)))
            .Add(c => c.PlaceholderVariant, MediaCardVariant.Cover)
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Find(".k7-virtual-grid").GetAttribute("style").Should().Contain("--item-ratio: 1 / 1");
    }

    [Test]
    public void Render_ShouldWaitForWidth_WhenItemsAreGivenAndWidthIsUnknown()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, ["a", "b", "c"])
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.FindAll(".k7-virtual-grid-row").Should().BeEmpty();
    }

    [Test]
    public async Task Render_ShouldShowRows_WhenItemsAreGivenAndWidthIsMeasured()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, ["a", "b", "c"])
            .Add<string>(c => c.ItemTemplate, item => item));

        await cut.InvokeAsync(() => cut.Instance.OnContainerWidthChanged(1920, 1080));

        cut.FindAll(".k7-virtual-grid-row").Should().NotBeEmpty();
    }

    [Test]
    public void OnGlideRangeAsync_ShouldReturnItemLabels_WhenItemsAreGiven()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, ["alpha", "beta", "gamma"])
            .Add(c => c.GlideItemLabel, item => GlideTileLabel.For(item.ToUpperInvariant(), null))
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Instance.OnGlideRangeAsync(1, 5).Select(label => label?.Title).Should().Equal("BETA", "GAMMA");
    }

    [Test]
    public void OnGlideRangeAsync_ShouldAskThePage_WhenItemsComeFromAProvider()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var asked = (First: -1, Count: -1);

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.ItemsProvider, _ => ValueTask.FromResult(new ItemsProviderResult<string>([], 0)))
            .Add(c => c.GlideLabels, (first, count) =>
            {
                asked = (first, count);
                return [GlideTileLabel.For("Movie", null), null];
            })
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Instance.OnGlideRangeAsync(16, 2).Select(label => label?.Title).Should().Equal("Movie", null);
        asked.Should().Be((16, 2));
    }

    [Test]
    public void OnGlideRangeAsync_ShouldReturnNothing_WhenNoLabelSourceIsGiven()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, ["alpha"])
            .Add<string>(c => c.ItemTemplate, item => item));

        cut.Instance.OnGlideRangeAsync(0, 4).Should().BeEmpty();
    }

    [TestCase(true, "B")]
    [TestCase(false, null)]
    public async Task Render_ShouldMarkEachCellWithItsInitial_WhenGlideLettersIsOn(bool glideLetters, string? expected)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7VirtualGrid<string>>(p => p
            .Add(c => c.Items, ["beta"])
            .Add(c => c.GlideItemLabel, item => GlideTileLabel.For(item, null))
            .Add(c => c.GlideLetters, glideLetters)
            .Add<string>(c => c.ItemTemplate, item => item));
        await cut.InvokeAsync(() => cut.Instance.OnContainerWidthChanged(1920, 1080));

        cut.Find(".k7-virtual-grid-row > div").GetAttribute("data-initial").Should().Be(expected);
    }

    [TestCase("Le Seigneur des anneaux", "Seigneur des anneaux, Le", "S")]
    [TestCase("Ete 85", null, "E")]
    [TestCase("\u00c9t\u00e9 85", null, "E")]
    [TestCase("2001", null, "#")]
    [TestCase("", null, "#")]
    public void GlideTileLabelFor_ShouldTakeTheSortInitial_WhenTitlesDiffer(string title, string? sortTitle, string expected)
    {
        var label = GlideTileLabel.For(title, sortTitle);

        label.Title.Should().Be(title);
        label.Initial.Should().Be(expected);
    }
}
