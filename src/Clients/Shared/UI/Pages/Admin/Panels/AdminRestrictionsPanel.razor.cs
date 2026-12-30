using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Rules;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminRestrictionsPanel
{
    [Inject] private IUserAdminService K7ServerService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IStringLocalizer<DynamicPlaylistDialog> SpL { get; set; } = default!;
    [Inject] private IStringLocalizer<LibraryBrowseFilters> BrowseL { get; set; } = default!;

    private const string BasePath = "/admin/restrictions";
    private const int SummaryRuleCount = 3;

    /// <summary>Profile whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? ProfileId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.AdminRestrictions;
    protected override JsonTypeInfo<AdminRestrictionsFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminRestrictionsFilterState;
    protected override AdminRestrictionsFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => ProfileId?.ToString();

    protected override string KeyOf(ContentRestrictionProfileDto item) => item.Id.ToString();

    protected override PagedListLoader<ContentRestrictionProfileDto> CreateLoader(AdminRestrictionsFilterState filters)
    {
        var request = new RestrictionProfilesPageRequest
        {
            InUse = filters.InUse,
            Search = filters.Search
        };
        return new(
            async (number, size) => await K7ServerService.GetContentRestrictionProfilesPageAsync(request, number, size),
            KeyOf,
            items => Task.FromResult(SettingsListFilters.Apply(items, request)));
    }

    // An older server ignores the id and sends the whole list.
    protected override async Task<ContentRestrictionProfileDto?> ReadItemAsync(string key) =>
        ParseGuid(key) is { } id
            ? (await K7ServerService.GetContentRestrictionProfilesPageAsync(new RestrictionProfilesPageRequest { Id = id }, 1, 1)).Items?.FirstOrDefault(item => item.Id == id)
            : null;

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminRestrictionsFilterState filters) => new Dictionary<string, string?>
    {
        ["used"] = filters.InUse?.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminRestrictionsFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseBool(query.GetValueOrDefault("used")),
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminRestrictionsFilterState filters) => filters.Search;

    protected override AdminRestrictionsFilterState WithSearch(AdminRestrictionsFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminRestrictionsFilterState ClearFilters(AdminRestrictionsFilterState filters) => new();

    protected override void OnSelectionFailed(Exception exception) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], exception.Message), K7Severity.Error);

    private async Task OpenCreateDialog()
    {
        var parameters = new K7DialogParameters<AdminRestrictionProfileDialog>
        {
            { x => x.IsNew, true }
        };
        await ShowDialog(parameters);
    }

    private async Task OpenEditDialog(ContentRestrictionProfileDto profile)
    {
        var parameters = new K7DialogParameters<AdminRestrictionProfileDialog>
        {
            { x => x.IsNew, false },
            { x => x.ProfileId, profile.Id },
            { x => x.InitialName, profile.Name },
            { x => x.InitialDescription, profile.Description },
            { x => x.InitialRuleFilter, profile.RuleFilter }
        };
        await ShowDialog(parameters);
    }

    private async Task CreateFromTemplate(TemplateDefinition template)
    {
        var parameters = new K7DialogParameters<AdminRestrictionProfileDialog>
        {
            { x => x.IsNew, true },
            { x => x.InitialName, L[template.Name] },
            { x => x.InitialDescription, L[template.Description] },
            { x => x.InitialRuleFilter, BuildTemplateRuleFilter(template) }
        };
        await ShowDialog(parameters);
    }

    private static RuleGroupDto BuildTemplateRuleFilter(TemplateDefinition template) => new()
    {
        MatchCondition = template.MatchCondition == RestrictionMatchCondition.All
            ? RuleMatchCondition.All
            : RuleMatchCondition.Any,
        Items = template.Rules.Select<TemplateRule, RuleGroupItemDto>(r => new ConditionRuleItemDto
        {
            Field = r.Field.ToString(),
            Operator = MapToRuleOperator(r.Operator),
            Value = r.Value
        }).ToList()
    };

    private async Task ShowDialog(K7DialogParameters<AdminRestrictionProfileDialog> parameters)
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminRestrictionProfileDialog>(L["ProfileTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
            await ReloadAsync();
    }

    private async Task PreviewRestrictedMedias(ContentRestrictionProfileDto profile)
    {
        var parameters = new K7DialogParameters<AdminRestrictedMediasDialog>
        {
            { x => x.ProfileId, profile.Id },
            { x => x.ProfileName, profile.Name }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AdminRestrictedMediasDialog>(L["RestrictedMediaTitle"], parameters, options);
    }

    private async Task ConfirmDelete(ContentRestrictionProfileDto profile)
    {
        var parameters = new K7DialogParameters<ConfirmDeleteUserDialog>
        {
            { x => x.DisplayName, profile.Name }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<ConfirmDeleteUserDialog>(L["DeleteProfileTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            try
            {
                await K7ServerService.DeleteContentRestrictionProfileAsync(profile.Id);
                Snackbar.Add(L["ProfileDeleted"], K7Severity.Success);
                await ReloadAfterDeleteAsync([KeyOf(profile)]);
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (SelectedCount == 0 || SelectionBusy)
            return;

        var ids = SelectedKeys.Select(Guid.Parse).ToList();
        var count = ids.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        SelectionBusy = true;
        var failed = 0;
        var deleted = new List<string>();

        try
        {
            foreach (var id in ids)
            {
                try
                {
                    await K7ServerService.DeleteContentRestrictionProfileAsync(id);
                    deleted.Add(id.ToString());
                }
                catch
                {
                    failed++;
                }
            }
        }
        finally
        {
            SelectionBusy = false;
        }

        ExitSelectionMode();
        await ReloadAfterDeleteAsync(deleted);

        if (failed == 0)
            Snackbar.Add(string.Format(L["DeleteSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["DeleteSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["DeleteSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }

    /// <summary>Conditions of the filter, nested groups included, in reading order.</summary>
    private static List<ConditionRuleItemDto> GetConditions(RuleGroupDto filter)
    {
        var conditions = new List<ConditionRuleItemDto>();
        CollectConditions(filter.Items, conditions);
        return conditions;
    }

    private static void CollectConditions(IReadOnlyList<RuleGroupItemDto> items, List<ConditionRuleItemDto> conditions)
    {
        foreach (var item in items)
        {
            if (item is ConditionRuleItemDto condition)
                conditions.Add(condition);
            else if (item is NestedGroupItemDto group)
                CollectConditions(group.Items, conditions);
        }
    }

    /// <summary>One line for the list: the first rules, then how many are left.</summary>
    private string GetRulesSummary(ContentRestrictionProfileDto profile)
    {
        var rules = GetConditions(profile.RuleFilter);
        if (rules.Count == 0)
            return L["NoRules"];

        var summary = string.Join(", ", rules.Take(SummaryRuleCount).Select(FormatRule));
        return rules.Count > SummaryRuleCount
            ? string.Format(L["RulesSummaryMore"], summary, rules.Count - SummaryRuleCount)
            : summary;
    }

    private IReadOnlyList<string> GetRuleBadges(ContentRestrictionProfileDto profile)
    {
        var count = GetConditions(profile.RuleFilter).Count;
        return count > 0 ? [string.Format(L["BadgeRules"], count)] : [];
    }

    private IReadOnlyList<string> GetUserBadges(ContentRestrictionProfileDto profile) =>
        profile.UserCount > 0 ? [string.Format(L["ChipUsers"], profile.UserCount)] : [];

    private string FormatRule(ConditionRuleItemDto rule)
    {
        var field = RuleFieldLocalization.GetFieldLabel(rule.Field, SpL, BrowseL);
        var op = rule.Operator switch
        {
            RuleOperator.Equals => "=",
            RuleOperator.NotEquals => "!=",
            RuleOperator.Contains => L["OperatorContains"].Value,
            RuleOperator.NotContains => L["OperatorNotContains"].Value,
            RuleOperator.GreaterThan => ">",
            RuleOperator.LessThan => "<",
            RuleOperator.GreaterThanOrEqual => ">=",
            RuleOperator.LessThanOrEqual => "<=",
            RuleOperator.IsEmpty => L["OperatorIsEmpty"].Value,
            RuleOperator.IsNotEmpty => L["OperatorIsNotEmpty"].Value,
            _ => rule.Operator.ToString()
        };
        if (rule.Operator is RuleOperator.IsEmpty or RuleOperator.IsNotEmpty)
            return $"{field} {op}";
        return $"{field} {op} {rule.Value}";
    }

    public sealed record TemplateDefinition(string Name, string Description, RestrictionMatchCondition MatchCondition, List<TemplateRule> Rules);

    public sealed record TemplateRule(RestrictionField Field, RestrictionOperator Operator, string? Value = null);

    public static class Templates
    {
        public static readonly TemplateDefinition ChildFriendly = new(
            "TemplateChildFriendly",
            "TemplateChildFriendlyDesc",
            RestrictionMatchCondition.Any,
            [
                new(RestrictionField.ContentRating, RestrictionOperator.IsEmpty),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "12"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "16"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "18"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "PG-13"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "R"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "NC-17"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "TV-14"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "TV-MA"),
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Horreur"),
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Horror"),
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Thriller"),
            ]);

        public static readonly TemplateDefinition Family12 = new(
            "TemplateFamily12",
            "TemplateFamily12Desc",
            RestrictionMatchCondition.Any,
            [
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "16"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "18"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "R"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "NC-17"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "TV-MA"),
            ]);

        public static readonly TemplateDefinition Teen16 = new(
            "TemplateTeen16",
            "TemplateTeen16Desc",
            RestrictionMatchCondition.Any,
            [
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "18"),
                new(RestrictionField.ContentRating, RestrictionOperator.Equals, "NC-17"),
            ]);

        public static readonly TemplateDefinition NoHorror = new(
            "TemplateNoHorror",
            "TemplateNoHorrorDesc",
            RestrictionMatchCondition.Any,
            [
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Horreur"),
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Horror"),
                new(RestrictionField.Genre, RestrictionOperator.Equals, "Thriller"),
            ]);
    }

    private static RuleOperator MapToRuleOperator(RestrictionOperator op) => op switch
    {
        RestrictionOperator.Equals => RuleOperator.Equals,
        RestrictionOperator.NotEquals => RuleOperator.NotEquals,
        RestrictionOperator.Contains => RuleOperator.Contains,
        RestrictionOperator.NotContains => RuleOperator.NotContains,
        RestrictionOperator.GreaterThan => RuleOperator.GreaterThan,
        RestrictionOperator.LessThan => RuleOperator.LessThan,
        RestrictionOperator.GreaterThanOrEqual => RuleOperator.GreaterThanOrEqual,
        RestrictionOperator.LessThanOrEqual => RuleOperator.LessThanOrEqual,
        RestrictionOperator.IsEmpty => RuleOperator.IsEmpty,
        RestrictionOperator.IsNotEmpty => RuleOperator.IsNotEmpty,
        _ => RuleOperator.Equals
    };
}
