using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Rules;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

public partial class K7RuleEditor : ComponentBase
{
    [Parameter] public RuleGroupDto Value { get; set; } = new() { MatchCondition = RuleMatchCondition.All, Items = [] };
    [Parameter] public EventCallback<RuleGroupDto> ValueChanged { get; set; }
    [Parameter] public IReadOnlyList<RuleFieldDescriptorDto> FieldDescriptors { get; set; } = [];
    [Parameter] public Func<string, string, CancellationToken, Task<IReadOnlyList<string>>>? SearchSuggestionsAsync { get; set; }
    [Parameter] public Func<string, string, CancellationToken, Task<IReadOnlyList<RuleFieldOptionDto>>>? SearchSuggestionOptionsAsync { get; set; }
    [Parameter] public Func<string, string, CancellationToken, Task<string?>>? ResolveSearchDisplayAsync { get; set; }
    /// <summary>
    /// When true for a field, typed text searches only. The stored value updates on suggestion select.
    /// Use for id fields that show name hints.
    /// </summary>
    [Parameter] public Func<string, bool>? CommitSearchOnSelectOnly { get; set; }
    [Parameter] public string Class { get; set; } = "";
    /// <summary>Shown when the root group has no conditions yet.</summary>
    [Parameter] public string? EmptyHint { get; set; }

    private EditGroup _root = new();

    protected override void OnParametersSet()
    {
        if (MediaBrowseFilterPresets.AreEquivalent(Value, ToDto(_root)))
            return;

        _root = FromDto(Value);
    }

    private string GetOperatorLabel(RuleOperator op) => op switch
    {
        RuleOperator.Equals => L["OpEquals"],
        RuleOperator.NotEquals => L["OpNotEquals"],
        RuleOperator.Contains => L["OpContains"],
        RuleOperator.NotContains => L["OpNotContains"],
        RuleOperator.GreaterThan => L["OpGreaterThan"],
        RuleOperator.LessThan => L["OpLessThan"],
        RuleOperator.GreaterThanOrEqual => L["OpGreaterThanOrEqual"],
        RuleOperator.LessThanOrEqual => L["OpLessThanOrEqual"],
        RuleOperator.BeginsWith => L["OpBeginsWith"],
        RuleOperator.EndsWith => L["OpEndsWith"],
        RuleOperator.InLast => L["OpInLast"],
        RuleOperator.IsEmpty => L["OpIsEmpty"],
        RuleOperator.IsNotEmpty => L["OpIsNotEmpty"],
        _ => op.ToString()
    };

    // Fixed order (movies, series, music), whatever order the descriptor lists them in.
    private static IEnumerable<RuleFieldMediaFamily> GetScopeFamilies(RuleFieldDescriptorDto field) =>
        field.MediaFamilies.Distinct().Order();

    private string GetScopeLabel(RuleFieldMediaFamily family) => family switch
    {
        RuleFieldMediaFamily.Movies => L["ScopeMovies"],
        RuleFieldMediaFamily.Series => L["ScopeSeries"],
        RuleFieldMediaFamily.Music => L["ScopeMusic"],
        _ => family.ToString()
    };

    private static string GetScopeChipClass(RuleFieldMediaFamily family) => family switch
    {
        RuleFieldMediaFamily.Movies => "k7-rule-scope-chip k7-rule-scope-chip--movies",
        RuleFieldMediaFamily.Series => "k7-rule-scope-chip k7-rule-scope-chip--series",
        RuleFieldMediaFamily.Music => "k7-rule-scope-chip k7-rule-scope-chip--music",
        _ => "k7-rule-scope-chip"
    };

    private string GetConditionTitle(int number) => string.Format(L["ConditionTitle"], number);

    private string GetGroupTitle(int number) => string.Format(L["GroupTitle"], number);

    private string GetValuePlaceholder(EditRule rule, RuleFieldDescriptorDto? descriptor)
    {
        if (rule.Operator == RuleOperator.InLast)
            return L["ValuePlaceholderDays"];

        return descriptor?.ValuePlaceholder ?? L["ValuePlaceholderDefault"];
    }

    private async Task<IReadOnlyList<RuleFieldOptionDto>> SearchForFieldOptionsAsync(
        string field,
        string text,
        CancellationToken cancellationToken)
    {
        if (SearchSuggestionOptionsAsync is not null)
        {
            var options = await SearchSuggestionOptionsAsync(field, text, cancellationToken);
            if (options.Count > 0 || CommitSearchOnSelectOnly?.Invoke(field) == true)
                return options;
        }

        if (SearchSuggestionsAsync is null)
            return [];

        var strings = await SearchSuggestionsAsync(field, text, cancellationToken);
        return strings
            .Select(s => new RuleFieldOptionDto { Value = s, Label = s })
            .ToList();
    }

    private void OnMatchConditionChanged(EditGroup group, RuleMatchCondition value)
    {
        group.MatchCondition = value;
        NotifyChanged();
    }

    private void OnFieldChanged(EditGroup group, int index, string field)
    {
        var rule = (EditRule)group.Items[index];
        rule.Field = field;
        var descriptor = GetDescriptor(field);
        if (descriptor is not null && !descriptor.Operators.Contains(rule.Operator))
            rule.Operator = descriptor.Operators[0];
        rule.Value = null;
        NotifyChanged();
    }

    private void OnOperatorChanged(EditGroup group, int index, RuleOperator op)
    {
        var rule = (EditRule)group.Items[index];
        rule.Operator = op;
        NotifyChanged();
    }

    private (EditGroup Group, int Index)? _openFieldPicker;

    private bool HasGroupedFields =>
        FieldDescriptors.Any(f => !string.IsNullOrWhiteSpace(f.Group));

    private IReadOnlyList<K7GroupedListGroup<RuleFieldDescriptorDto>> FieldGroups =>
        FieldDescriptors
            .GroupBy(f => f.Group ?? "")
            .Select(g => new K7GroupedListGroup<RuleFieldDescriptorDto>
            {
                Key = string.IsNullOrWhiteSpace(g.Key) ? "Other" : g.Key,
                Label = string.IsNullOrWhiteSpace(g.Key) ? L["GroupOther"] : g.Key,
                Items = g.ToList()
            })
            .ToList();

    private bool IsFieldPickerOpen(EditGroup group, int index) =>
        _openFieldPicker is { } open && ReferenceEquals(open.Group, group) && open.Index == index;

    private void ToggleFieldPicker(EditGroup group, int index)
    {
        if (IsFieldPickerOpen(group, index))
            _openFieldPicker = null;
        else
            _openFieldPicker = (group, index);
    }

    private void OnGroupedFieldSelected(EditGroup group, int index, string field)
    {
        OnFieldChanged(group, index, field);
        _openFieldPicker = null;
    }

    private void OnValueChanged(EditGroup group, int index, string? value)
    {
        var rule = (EditRule)group.Items[index];
        rule.Value = value;
        NotifyChanged();
    }

    private void AddRule(EditGroup group)
    {
        var defaultField = FieldDescriptors.FirstOrDefault();
        group.Items.Add(new EditRule
        {
            Field = defaultField?.FieldName ?? "",
            Operator = defaultField?.Operators.FirstOrDefault() ?? RuleOperator.Equals
        });
        NotifyChanged();
    }

    private void AddGroup(EditGroup group)
    {
        group.Items.Add(new EditGroup { MatchCondition = RuleMatchCondition.All });
        NotifyChanged();
    }

    private void RemoveItem(EditGroup group, int index)
    {
        group.Items.RemoveAt(index);
        NotifyChanged();
    }

    private void NotifyChanged()
    {
        Value = ToDto(_root);
        ValueChanged.InvokeAsync(Value);
    }

    private static EditGroup FromDto(RuleGroupDto dto) => new()
    {
        MatchCondition = dto.MatchCondition,
        Items = dto.Items.Select<RuleGroupItemDto, EditItem>(item => item switch
        {
            ConditionRuleItemDto r => new EditRule { Field = r.Field, Operator = r.Operator, Value = r.Value },
            NestedGroupItemDto g => FromDto(new RuleGroupDto { MatchCondition = g.MatchCondition, Items = g.Items }),
            _ => throw new InvalidOperationException()
        }).ToList()
    };

    private static RuleGroupDto ToDto(EditGroup group) => new()
    {
        MatchCondition = group.MatchCondition,
        Items = group.Items.Select<EditItem, RuleGroupItemDto>(item => item switch
        {
            EditRule r => new ConditionRuleItemDto { Field = r.Field, Operator = r.Operator, Value = r.Value },
            EditGroup g => new NestedGroupItemDto { MatchCondition = g.MatchCondition, Items = ToDto(g).Items },
            _ => throw new InvalidOperationException()
        }).ToList()
    };

    internal abstract class EditItem;

    internal sealed class EditRule : EditItem
    {
        public string Field { get; set; } = "";
        public RuleOperator Operator { get; set; }
        public string? Value { get; set; }
    }

    internal sealed class EditGroup : EditItem
    {
        public RuleMatchCondition MatchCondition { get; set; }
        public List<EditItem> Items { get; set; } = [];
    }

    private RuleFieldDescriptorDto? GetDescriptor(string fieldName) =>
        FieldDescriptors.FirstOrDefault(f => f.FieldName == fieldName);

    private static bool IsUnaryOperator(RuleOperator op) =>
        op is RuleOperator.IsEmpty or RuleOperator.IsNotEmpty;

    private static string GetInputType(RuleFieldDescriptorDto? descriptor) => descriptor?.ValueType switch
    {
        RuleFieldValueType.Number => "number",
        RuleFieldValueType.Date => "date",
        _ => "text"
    };

    private sealed class RenderCounters
    {
        private int _condition;
        private int _group;

        public int NextCondition() => ++_condition;

        public int NextGroup() => ++_group;
    }
}
