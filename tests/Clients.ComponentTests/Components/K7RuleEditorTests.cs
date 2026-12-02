using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Rules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7RuleEditorTests
{
    private static readonly RuleFieldDescriptorDto[] Fields =
    [
        new()
        {
            FieldName = "Title",
            DisplayName = "Title",
            ValueType = RuleFieldValueType.Text,
            Operators = [RuleOperator.Equals]
        },
        new()
        {
            FieldName = "Studio",
            DisplayName = "Studio",
            ValueType = RuleFieldValueType.Text,
            Operators = [RuleOperator.Equals],
            // Listed out of order on purpose: the editor must sort them.
            MediaFamilies = [RuleFieldMediaFamily.Series, RuleFieldMediaFamily.Movies]
        }
    ];

    [Test]
    public void Render_ShouldShowOneScopeChipPerFamilyInFixedOrder_WhenFieldIsScoped()
    {
        using var ctx = CreateContext();

        var cut = RenderEditor(ctx, "Studio");

        var option = FindFieldOption(cut, "Studio");
        option.QuerySelectorAll(".k7-rule-scope-chip").Select(c => c.TextContent.Trim())
            .Should().Equal("ScopeMovies", "ScopeSeries");
        option.QuerySelector(".k7-rule-scope-chip--movies").Should().NotBeNull();
        option.QuerySelector(".k7-rule-scope-chip--series").Should().NotBeNull();
    }

    [Test]
    public void Render_ShouldShowNoScopeChip_WhenFieldAppliesToEveryMedia()
    {
        using var ctx = CreateContext();

        var cut = RenderEditor(ctx, "Title");

        FindFieldOption(cut, "Title").QuerySelectorAll(".k7-rule-scope-chip").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldKeepScopeChipsOutOfClosedSelect_WhenScopedFieldIsSelected()
    {
        using var ctx = CreateContext();

        var cut = RenderEditor(ctx, "Studio");

        // Index 0 is the match condition select of the group; the field select comes next.
        var closedSelect = cut.FindAll(".k7-select-text")[1];
        closedSelect.TextContent.Trim().Should().Be("Studio");
        closedSelect.QuerySelectorAll(".k7-rule-scope-chip").Should().BeEmpty();
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        ctx.Services.AddSingleton(CreateLocalizer<IStringLocalizer<K7RuleEditor>>());
        ctx.Services.AddSingleton(CreateLocalizer<IStringLocalizer<SharedResource>>());
        return ctx;
    }

    private static T CreateLocalizer<T>()
        where T : class, IStringLocalizer
    {
        var localizer = Substitute.For<T>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        return localizer;
    }

    private static IRenderedComponent<K7RuleEditor> RenderEditor(BunitContext ctx, string selectedField) =>
        ctx.Render<K7RuleEditor>(parameters => parameters
            .Add(p => p.FieldDescriptors, Fields)
            .Add(p => p.Value, new RuleGroupDto
            {
                MatchCondition = RuleMatchCondition.All,
                Items =
                [
                    new ConditionRuleItemDto { Field = selectedField, Operator = RuleOperator.Equals, Value = "x" }
                ]
            }));

    private static AngleSharp.Dom.IElement FindFieldOption(IRenderedComponent<K7RuleEditor> cut, string label) =>
        cut.FindAll(".k7-rule-field-option")
            .Single(o => o.QuerySelector(".k7-rule-field-option__label")!.TextContent.Trim() == label);
}
