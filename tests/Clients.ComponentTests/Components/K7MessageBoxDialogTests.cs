using AwesomeAssertions;
using Bunit;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components.Dialogs;
using NSubstitute;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7MessageBoxDialogTests
{
    [Test]
    public void Render_ShouldStartOnTheMainAction_WhenNothingIsDeleted()
    {
        using var ctx = new BunitContext();

        var cut = Render(ctx, danger: false, cancel: "Cancel");

        cut.FindAll("[data-initial-focus]").Should().ContainSingle().Which.ClassList.Should().Contain("k7-btn--primary");
    }

    [Test]
    public void Render_ShouldStartOnCancelWithARedAction_WhenItDeletes()
    {
        using var ctx = new BunitContext();

        var cut = Render(ctx, danger: true, cancel: "Cancel");

        cut.FindAll("[data-initial-focus]").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Cancel");
        cut.FindAll(".k7-btn--error").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Yes");
    }

    [Test]
    public void Render_ShouldStartOnTheOnlyAction_WhenItDeletesWithoutCancel()
    {
        using var ctx = new BunitContext();

        var cut = Render(ctx, danger: true, cancel: null);

        cut.FindAll("[data-initial-focus]").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Yes");
    }

    private static IRenderedComponent<K7MessageBoxDialog> Render(BunitContext ctx, bool danger, string? cancel) =>
        ctx.Render<K7MessageBoxDialog>(p => p
            .AddCascadingValue(Substitute.For<IK7DialogInstance>())
            .Add(x => x.Message, "Message")
            .Add(x => x.YesText, "Yes")
            .Add(x => x.CancelText, cancel)
            .Add(x => x.Danger, danger));
}
