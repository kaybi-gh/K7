using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7NumberStepperTests
{
    [TestCase(1, 4)]
    [TestCase(0, 2)]
    public void Click_ShouldMoveOneStep_WhenInsideTheRange(int button, int expected)
    {
        // Arrange
        var changes = new List<int>();
        using var ctx = CreateContext();
        var cut = Render(ctx, 3, changes);

        // Act
        cut.FindAll("button")[button].Click();

        // Assert
        changes.Should().Equal(expected);
    }

    [TestCase(0, 0)]
    [TestCase(1, 5)]
    public void Click_ShouldChangeNothingAndStayFocusable_WhenAtAnEnd(int button, int value)
    {
        // Arrange
        var changes = new List<int>();
        using var ctx = CreateContext();
        var cut = Render(ctx, value, changes);

        // Act
        cut.FindAll("button")[button].Click();

        // Assert
        changes.Should().BeEmpty();
        var end = cut.FindAll("button")[button];
        end.HasAttribute("disabled").Should().BeFalse();
        end.GetAttribute("aria-disabled").Should().Be("true");
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        return ctx;
    }

    private static IRenderedComponent<K7NumberStepper> Render(BunitContext ctx, int value, List<int> changes) =>
        ctx.Render<K7NumberStepper>(p => p
            .Add(c => c.Value, value)
            .Add(c => c.Max, 5)
            .Add(c => c.AriaLabel, "Tasks")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<int>(new object(), changes.Add)));
}
