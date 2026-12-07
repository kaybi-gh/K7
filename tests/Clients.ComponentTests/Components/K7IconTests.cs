using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7IconTests
{
    private static string ClassOf(Action<ComponentParameterCollectionBuilder<K7Icon>> parameters)
    {
        using var ctx = new BunitContext();
        return ctx.Render(parameters).Find("i").ClassName!;
    }

    [Test]
    public void Icon_ShouldDrawTheClassesItIsGiven() =>
        ClassOf(p => p.Add(x => x.Icon, Phosphor.Clock)).Should().StartWith("ph ph-clock k7-icon");

    [Test]
    public void Name_ShouldDrawTheIconOfThatName() =>
        ClassOf(p => p.Add(x => x.Name, "vinyl-record")).Should().StartWith("ph ph-vinyl-record k7-icon");

    [Test]
    public void Name_ShouldTakeTheClassesOfAnIconAsTheyAre() =>
        ClassOf(p => p.Add(x => x.Name, "ph-fill ph-check-circle")).Should().StartWith("ph-fill ph-check-circle k7-icon");

    [Test]
    public void Icon_ShouldWinOverName() =>
        ClassOf(p => p.Add(x => x.Icon, Phosphor.Clock).Add(x => x.Name, "vinyl-record")).Should().StartWith("ph ph-clock k7-icon");

    [Test]
    public void Icon_ShouldDrawNoGlyph_WhenItIsGivenNothing() =>
        ClassOf(_ => { }).Should().StartWith("k7-icon");
}
