using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7ColorPickerTests
{
    [TestCase("#D9B060", "#d9b060")]
    [TestCase(" d9b060 ", "#d9b060")]
    [TestCase("#fa0", "#ffaa00")]
    public void Code_ShouldChangeTheColor_WhenItIsAHexCode(string typed, string expected)
    {
        using var ctx = CreateContext();
        var picked = new List<string>();
        var cut = Render(ctx, picked);

        cut.Find("input[type=text]").Change(typed);

        picked.Should().Equal(expected);
        cut.Find("input[type=text]").GetAttribute("value").Should().Be(expected);
        cut.Find("input[type=color]").GetAttribute("value").Should().Be(expected);
    }

    [TestCase("")]
    [TestCase("#12345")]
    [TestCase("#gggggg")]
    [TestCase("red")]
    public void Code_ShouldKeepTheColorAndSaySo_WhenItIsNotAHexCode(string typed)
    {
        using var ctx = CreateContext();
        var picked = new List<string>();
        var cut = Render(ctx, picked);

        cut.Find("input[type=text]").Change(typed);

        picked.Should().BeEmpty();
        cut.Find("input[type=color]").GetAttribute("value").Should().Be("#112233");
        cut.FindAll(".k7-field-error").Should().ContainSingle();
    }

    [Test]
    public void Code_ShouldChangeTheColorOnce_WhenEnterThenLeavingTheField()
    {
        using var ctx = CreateContext();
        var picked = new List<string>();
        var cut = Render(ctx, picked);

        cut.Find("input[type=text]").Input("#fa0");
        picked.Should().BeEmpty();
        cut.Find("input[type=text]").KeyUp("Enter");
        cut.Find("input[type=text]").Change("#ffaa00");

        picked.Should().Equal("#ffaa00");
    }

    [Test]
    public void Pick_ShouldClearTheError_WhenTheCodeWasWrong()
    {
        using var ctx = CreateContext();
        var picked = new List<string>();
        var cut = Render(ctx, picked);
        cut.Find("input[type=text]").Change("red");

        cut.Find("input[type=color]").Input("#445566");

        picked.Should().Equal("#445566");
        cut.FindAll(".k7-field-error").Should().BeEmpty();
        cut.Find("input[type=text]").GetAttribute("value").Should().Be("#445566");
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        return ctx;
    }

    private static IRenderedComponent<K7ColorPicker> Render(BunitContext ctx, List<string> picked) =>
        ctx.Render<K7ColorPicker>(p => p
            .Add(x => x.Value, "#112233")
            .Add(x => x.ValueChanged, picked.Add));
}
