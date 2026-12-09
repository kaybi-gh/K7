using K7.Clients.Shared.UI.Components;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7OptionListTests
{
    private static readonly IReadOnlyList<ButtonGroupOption<string>> Options =
    [
        new("a", "First"),
        new("b", "Second"),
        new("c", "Third")
    ];

    [Test]
    public void Render_ShouldMarkOnlyTheCurrentValueAsChecked()
    {
        // Arrange
        using var ctx = new BunitContext();

        // Act
        var cut = ctx.Render<K7OptionList<string>>(p => p
            .Add(c => c.Options, Options)
            .Add(c => c.Value, "b"));

        // Assert
        var items = cut.FindAll("[role=radio]");
        items.Should().HaveCount(3);
        items.Select(i => i.GetAttribute("aria-checked")).Should().Equal("false", "true", "false");
    }

    [Test]
    public void Render_ShouldOutlineTheRowsAndEndTheOthersWithAChevron_WhenAsked()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7OptionList<string>>(p => p
            .Add(c => c.Options, Options)
            .Add(c => c.Value, "b")
            .Add(c => c.Outlined, true)
            .Add(c => c.Chevrons, true));

        cut.Find(".k7-option-list").ClassList.Should().Contain("k7-option-list--outlined");
        cut.FindAll(".k7-option-list__chevron").Should().HaveCount(2, "the picked option shows its check instead");
    }

    [Test]
    public void Render_ShouldShowNoChevronAndNoIcon_ByDefault()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7OptionList<string>>(p => p.Add(c => c.Options, Options));

        cut.FindAll(".k7-option-list__chevron, .k7-option-list__icon").Should().BeEmpty();
        cut.Find(".k7-option-list").ClassList.Should().NotContain("k7-option-list--outlined");
    }

    [Test]
    public void Click_ShouldRaiseValueChanged_WhenOptionIsNotSelected()
    {
        // Arrange
        using var ctx = new BunitContext();
        string? picked = null;
        var cut = ctx.Render<K7OptionList<string>>(p => p
            .Add(c => c.Options, Options)
            .Add(c => c.Value, "a")
            .Add(c => c.ValueChanged, value => picked = value));

        // Act
        cut.FindAll("[role=radio]")[2].Click();

        // Assert
        picked.Should().Be("c");
    }

    [Test]
    public void Click_ShouldNotRaiseValueChanged_WhenOptionIsAlreadySelected()
    {
        // Arrange
        using var ctx = new BunitContext();
        var raised = false;
        var cut = ctx.Render<K7OptionList<string>>(p => p
            .Add(c => c.Options, Options)
            .Add(c => c.Value, "a")
            .Add(c => c.ValueChanged, _ => raised = true));

        // Act
        cut.FindAll("[role=radio]")[0].Click();

        // Assert
        raised.Should().BeFalse();
    }
}
