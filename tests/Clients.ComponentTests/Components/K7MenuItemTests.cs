using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7MenuItemTests
{
    [TestCase(null, false, "menuitem", null)]
    [TestCase(true, false, "menuitemcheckbox", "true")]
    [TestCase(false, false, "menuitemcheckbox", "false")]
    [TestCase(true, true, "menuitemradio", "true")]
    public void Render_ShouldTellItsState_WhenItIsAnOption(bool? isChecked, bool radio, string role, string? state)
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7MenuItem>(p => p
            .Add(x => x.Checked, isChecked)
            .Add(x => x.Radio, radio));

        var button = cut.Find("button");
        button.GetAttribute("role").Should().Be(role);
        button.GetAttribute("aria-checked").Should().Be(state);
        cut.FindAll(".k7-menu-item-check").Should().HaveCount(isChecked is null ? 0 : 1);
    }
}
