using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7SliderTests
{
    [Test]
    public void Render_ShouldHaveActivatableAttribute()
    {
        // Arrange
        using var ctx = new BunitContext();

        // Act
        var cut = ctx.Render<K7Slider<double>>();

        // Assert
        var input = cut.Find("input[type='range']");
        input.HasAttribute("data-sn-activatable").Should().BeTrue();
    }

    [Test]
    public void Render_WithLabelAndFormatValue_ShouldShowInlineValue()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7Slider<double>>(parameters => parameters
            .Add(p => p.Label, "Volume")
            .Add(p => p.Value, -14.0)
            .Add(p => p.FormatValue, v => $"{v:F0} LUFS")
            .Add(p => p.Min, 0.0)
            .Add(p => p.Max, 100.0));

        cut.Markup.Should().Contain("Volume");
        cut.Markup.Should().Contain("-14 LUFS");
    }

    [TestCase(-6, "--slider-value: 0; ", "k7-slider--empty")]
    [TestCase(0, "--slider-value: 0.5; ", null)]
    [TestCase(6, "--slider-value: 1; ", "k7-slider--full")]
    [TestCase(40, "--slider-value: 1; ", "k7-slider--full")]
    public void Render_ShouldFillTheBarFromTheStart(double value, string style, string? endClass)
    {
        using var ctx = new BunitContext();

        var wrap = RenderGain(ctx, value, null).Find(".k7-slider-wrap");

        wrap.GetAttribute("style").Should().StartWith(style);
        wrap.ClassList.Where(c => c is "k7-slider--empty" or "k7-slider--full")
            .Should().BeEquivalentTo(endClass is null ? [] : new[] { endClass });
    }

    [TestCase(-3, "--slider-value: 0.25; --slider-origin: 0.5", "k7-slider--below")]
    [TestCase(0, "--slider-value: 0.5; --slider-origin: 0.5", "k7-slider--at-origin")]
    [TestCase(3, "--slider-value: 0.75; --slider-origin: 0.5", null)]
    public void Render_ShouldFillTheBarFromTheOrigin_WhenThereIsOne(double value, string style, string? sideClass)
    {
        using var ctx = new BunitContext();

        var wrap = RenderGain(ctx, value, 0).Find(".k7-slider-wrap");

        wrap.GetAttribute("style").Should().Be(style);
        wrap.ClassList.Should().Contain("k7-slider--origin");
        wrap.ClassList.Where(c => c is "k7-slider--below" or "k7-slider--at-origin")
            .Should().BeEquivalentTo(sideClass is null ? [] : new[] { sideClass });
    }

    [TestCase(-6, "k7-slider--empty")]
    [TestCase(6, "k7-slider--full")]
    public void Render_ShouldReachTheEnd_WhenThereIsAnOrigin(double value, string endClass)
    {
        using var ctx = new BunitContext();

        RenderGain(ctx, value, 0).Find(".k7-slider-wrap").ClassList.Should().Contain(["k7-slider--origin", endClass]);
    }

    [Test]
    [SetCulture("fr-FR")]
    public void Input_ShouldMoveTheBar_WhenTheValueIsOnlySentOnRelease()
    {
        using var ctx = new BunitContext();
        var cut = RenderGain(ctx, 0, null);

        cut.Find("input").Input("3");

        cut.Find(".k7-slider-wrap").GetAttribute("style").Should().StartWith("--slider-value: 0.75;");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Render_ShouldKeepThePlaceOfTheBar_WhenMuted(bool muted)
    {
        using var ctx = new BunitContext();

        var wrap = ctx.Render<K7Slider<double>>(p => p
            .Add(x => x.Min, 0.0)
            .Add(x => x.Max, 1.0)
            .Add(x => x.Value, 0.5)
            .Add(x => x.Muted, muted)).Find(".k7-slider-wrap");

        wrap.GetAttribute("style").Should().StartWith("--slider-value: 0.5");
        wrap.ClassList.Contains("k7-slider--muted").Should().Be(muted);
    }

    private static IRenderedComponent<K7Slider<double>> RenderGain(BunitContext ctx, double value, double? origin) =>
        ctx.Render<K7Slider<double>>(parameters => parameters
            .Add(p => p.Min, -6.0)
            .Add(p => p.Max, 6.0)
            .Add(p => p.Value, value)
            .Add(p => p.Origin, origin));
}
