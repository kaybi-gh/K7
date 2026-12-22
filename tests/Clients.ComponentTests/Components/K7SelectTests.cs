using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7SelectTests
{
    [Test]
    public void Render_ShouldHaveActivatableAttribute()
    {
        // Arrange
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        // Act
        var cut = ctx.Render<K7Select<string>>();

        // Assert
        var select = cut.Find("button.k7-select");
        select.ClassList.Should().Contain("focusable");
    }

    private static RenderFragment Items(params (int Value, string Text)[] items) => builder =>
    {
        foreach (var (value, text) in items)
        {
            builder.OpenComponent<K7SelectItem<int>>(0);
            builder.SetKey(value);
            builder.AddAttribute(1, nameof(K7SelectItem<int>.Value), value);
            builder.AddAttribute(2, nameof(K7SelectItem<int>.Text), text);
            builder.CloseComponent();
        }
    };

    // The page that hosts the select holds the list: it is changed in place.
    private static void Replace(List<int> values, IReadOnlyList<int> changed)
    {
        var copy = changed.ToList();
        values.Clear();
        values.AddRange(copy);
    }

    [Test]
    public void Multiple_ShouldTickAndUntick_InTheOrderOfTheItems_AndStayOpen()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        List<int> values = [3];
        var cut = ctx.Render<K7Select<int>>(parameters => parameters
            .Add(select => select.Multiple, true)
            .Add(select => select.Values, values)
            .Add(select => select.ValuesChanged, changed => Replace(values, changed))
            .Add(select => select.ChildContent, Items((1, "One"), (2, "Two"), (3, "Three"))));
        cut.Find("button.k7-select").Click();

        cut.FindAll(".k7-select-option")[0].Click();

        cut.WaitForAssertion(() => values.Should().Equal(1, 3));
        cut.WaitForAssertion(() => cut.FindAll(".k7-select-segment").Select(s => s.TextContent).Should().Equal("One", "Three"));
        cut.Find(".k7-select-text").GetAttribute("title").Should().Be("One, Three");
        cut.FindAll(".k7-select-option--selected").Should().HaveCount(2);
        cut.Find("[role=listbox]").HasAttribute("aria-multiselectable").Should().BeTrue();
        cut.FindAll(".k7-select-wrap--open").Should().ContainSingle();

        cut.FindAll(".k7-select-option")[2].Click();

        cut.WaitForAssertion(() => values.Should().Equal(1));
    }

    [Test]
    public void Items_ShouldShowTheirTick_WhenTheyOnlyHaveAText()
    {
        // Arrange
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        var items = Items((1, "One"), (2, "Two"));
        var cut = ctx.Render<K7Select<int>>(p => p
            .Add(x => x.Multiple, true)
            .Add(x => x.Values, [])
            .Add(x => x.ChildContent, items));

        // Act
        cut.Render(p => p.Add(x => x.Values, [2]));

        // Assert
        cut.FindAll("[role=option]").Select(option => option.GetAttribute("aria-selected") is not null)
            .Should().Equal(false, true);
        cut.FindAll(".ph-check").Should().ContainSingle();
    }

    [Test]
    public void Multiple_ShouldShowTheValuesAsOneLineOfSegments_WithTheFullListAsItsTitle()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        List<int> values = [1, 2, 3];

        var cut = ctx.Render<K7Select<int>>(parameters => parameters
            .Add(select => select.Multiple, true)
            .Add(select => select.Values, values)
            .Add(select => select.ChildContent, Items((1, "One"), (2, "Two"), (3, "Three"))));

        // One track holding one segment per value: the style keeps it on one line and cuts it with an ellipsis.
        cut.FindAll(".k7-select-text .k7-select-segments").Should().ContainSingle();
        cut.FindAll(".k7-select-segments .k7-select-segment").Select(s => s.TextContent).Should().Equal("One", "Two", "Three");
        cut.Find(".k7-select-text").GetAttribute("title").Should().Be("One, Two, Three");
    }

    [Test]
    public void Multiple_ShouldCountTheValuesPastTheSegmentsShown()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        List<int> values = [1, 2, 3, 4, 5];

        var cut = ctx.Render<K7Select<int>>(parameters => parameters
            .Add(select => select.Multiple, true)
            .Add(select => select.Values, values)
            .Add(select => select.ChildContent, Items((1, "One"), (2, "Two"), (3, "Three"), (4, "Four"), (5, "Five"))));

        cut.FindAll(".k7-select-segment").Select(s => s.TextContent).Should().Equal("One", "Two", "Three", "+2");
        cut.Find(".k7-select-segment--more").TextContent.Should().Be("+2");
        cut.Find(".k7-select-text").GetAttribute("title").Should().Be("One, Two, Three, Four, Five");
    }

    [Test]
    public void Single_ShouldShowItsValueAsText_WithoutSegments()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        var cut = ctx.Render<K7Select<int>>(parameters => parameters
            .Add(select => select.Value, 2)
            .Add(select => select.ChildContent, Items((1, "One"), (2, "Two"))));

        cut.FindAll(".k7-select-segment").Should().BeEmpty();
        cut.Find(".k7-select-text").TextContent.Trim().Should().Be("Two");
    }

    [Test]
    public void Multiple_ShouldShowThePlaceholder_AndClearEveryValue()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        List<int> values = [1, 2];
        var cut = ctx.Render<K7Select<int>>(parameters => parameters
            .Add(select => select.Multiple, true)
            .Add(select => select.Clearable, true)
            .Add(select => select.Placeholder, "Any")
            .Add(select => select.Values, values)
            .Add(select => select.ValuesChanged, changed => Replace(values, changed))
            .Add(select => select.ChildContent, Items((1, "One"), (2, "Two"))));

        cut.Find(".k7-select-clear").Click();

        values.Should().BeEmpty();
        cut.Find(".k7-select-text").TextContent.Should().Be("Any");
        cut.FindAll(".k7-select-clear").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldDisplayItemText_NotValue_OnFirstRender()
    {
        // Arrange
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        // Act
        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<K7Select<int>>(0);
            builder.AddAttribute(1, nameof(K7Select<int>.Value), 2);
            builder.AddAttribute(2, nameof(K7Select<int>.ChildContent), (RenderFragment)(childBuilder =>
            {
                childBuilder.OpenComponent<K7SelectItem<int>>(0);
                childBuilder.AddAttribute(1, nameof(K7SelectItem<int>.Value), 1);
                childBuilder.AddAttribute(2, nameof(K7SelectItem<int>.Text), "One");
                childBuilder.CloseComponent();

                childBuilder.OpenComponent<K7SelectItem<int>>(0);
                childBuilder.AddAttribute(1, nameof(K7SelectItem<int>.Value), 2);
                childBuilder.AddAttribute(2, nameof(K7SelectItem<int>.Text), "Two");
                childBuilder.CloseComponent();
            }));
            builder.CloseComponent();
        });

        // Assert
        cut.Find(".k7-select-text").TextContent.Should().Be("Two");
    }

    [Test]
    public void Render_ShouldDisplayItemContent_NotValue_WhenItemHasNoText()
    {
        // Arrange
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        var id = Guid.NewGuid();

        // Act
        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<K7Select<Guid?>>(0);
            builder.AddAttribute(1, nameof(K7Select<Guid?>.Value), (Guid?)id);
            builder.AddAttribute(2, nameof(K7Select<Guid?>.ChildContent), (RenderFragment)(childBuilder =>
            {
                childBuilder.OpenComponent<K7SelectItem<Guid?>>(0);
                childBuilder.AddAttribute(1, nameof(K7SelectItem<Guid?>.Value), (Guid?)id);
                childBuilder.AddAttribute(2, nameof(K7SelectItem<Guid?>.ChildContent), (RenderFragment)(itemBuilder =>
                    itemBuilder.AddContent(0, "Family profile")));
                childBuilder.CloseComponent();
            }));
            builder.CloseComponent();
        });

        // Assert
        var text = cut.Find(".k7-select-text").TextContent;
        text.Should().Contain("Family profile");
        text.Should().NotContain(id.ToString());
    }

    [Test]
    public void Render_ShouldShowHelperText_WhenProvided()
    {
        // Arrange
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        // Act
        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<K7Select<string>>(0);
            builder.AddAttribute(1, nameof(K7Select<string>.HelperText), "Pick a value");
            builder.CloseComponent();
        });

        // Assert
        cut.Find(".k7-field-helper").TextContent.Should().Be("Pick a value");
    }

    [Test]
    public async Task Toggle_ShouldKeepPlacedAndTeleportedClasses_WhenOpened()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Select<string>>(p => p.Add(c => c.Class, "library-toolbar-sort"));
        var button = cut.Find("button.k7-select");

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForAssertionAsync(() =>
        {
            var dropdown = cut.Find(".k7-select-dropdown");
            dropdown.ClassList.Should().Contain("k7-select-dropdown--open");
            dropdown.ClassList.Should().Contain("k7-select-dropdown--placed");
            dropdown.ClassList.Should().Contain("k7-select-dropdown--teleported");
        });

        cut.Render();

        var afterRender = cut.Find(".k7-select-dropdown");
        afterRender.ClassList.Should().Contain("k7-select-dropdown--placed");
        afterRender.ClassList.Should().Contain("k7-select-dropdown--teleported");
    }

    [Test]
    public async Task Toggle_ShouldDropPlacedAndTeleportedClasses_WhenClosed()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Select<string>>();
        var button = cut.Find("button.k7-select");

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForAssertionAsync(() =>
            cut.Find(".k7-select-dropdown").ClassList.Should().Contain("k7-select-dropdown--placed"));

        await cut.InvokeAsync(() => button.Click());
        await cut.WaitForAssertionAsync(() =>
        {
            var dropdown = cut.Find(".k7-select-dropdown");
            dropdown.ClassList.Should().NotContain("k7-select-dropdown--open");
            dropdown.ClassList.Should().NotContain("k7-select-dropdown--placed");
            dropdown.ClassList.Should().NotContain("k7-select-dropdown--teleported");
        });
    }
}
