using Bunit;
using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7ButtonGroupTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void Options_ShouldFollowDisabled_AndKeepTheActiveOne(bool disabled)
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ButtonGroup<string>>(p => p
            .Add(x => x.Options, [new("a", "A"), new("b", "B")])
            .Add(x => x.Value, "b")
            .Add(x => x.Disabled, disabled));

        cut.FindAll("button").Should().HaveCount(2)
            .And.OnlyContain(button => button.HasAttribute("disabled") == disabled);
        cut.Find(".k7-button-group-item--active").TextContent.Trim().Should().Be("B");
    }
}
