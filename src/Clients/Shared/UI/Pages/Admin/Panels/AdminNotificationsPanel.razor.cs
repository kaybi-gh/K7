using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminNotificationsPanel
{
    [Inject] private INotificationAdminService NotificationService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IStringLocalizer<EditNotificationRuleDialog> EventL { get; set; } = default!;

    private const string BasePath = "/admin/notifications";

    private List<NotificationEventDescriptorDto> _availableEvents = [];

    /// <summary>Rule whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? RuleId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.AdminNotifications;
    protected override JsonTypeInfo<AdminNotificationsFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminNotificationsFilterState;
    protected override AdminNotificationsFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => RuleId?.ToString();

    protected override string KeyOf(NotificationRuleDto item) => item.Id.ToString();

    protected override PagedListLoader<NotificationRuleDto> CreateLoader(AdminNotificationsFilterState filters)
    {
        var request = new NotificationRulesPageRequest
        {
            IsEnabled = filters.IsEnabled,
            Search = filters.Search
        };
        return new(
            async (number, size) => await NotificationService.GetNotificationRulesPageAsync(request, number, size),
            KeyOf,
            items => Task.FromResult(SettingsListFilters.Apply(items, request)));
    }

    // An older server ignores the id and sends the whole list.
    protected override async Task<NotificationRuleDto?> ReadItemAsync(string key) =>
        ParseGuid(key) is { } id
            ? (await NotificationService.GetNotificationRulesPageAsync(new NotificationRulesPageRequest { Id = id }, 1, 1)).Items?.FirstOrDefault(item => item.Id == id)
            : null;

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminNotificationsFilterState filters) => new Dictionary<string, string?>
    {
        ["enabled"] = filters.IsEnabled?.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminNotificationsFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseBool(query.GetValueOrDefault("enabled")),
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminNotificationsFilterState filters) => filters.Search;

    protected override AdminNotificationsFilterState WithSearch(AdminNotificationsFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminNotificationsFilterState ClearFilters(AdminNotificationsFilterState filters) => new();

    protected override void OnSelectionFailed(Exception exception) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], exception.Message), K7Severity.Error);

    protected override async Task LoadContextAsync()
    {
        try
        {
            _availableEvents = await NotificationService.GetAvailableEventsAsync();
        }
        catch
        {
            // The events show under their technical name.
        }
    }

    private string GetEventDisplayNames(IReadOnlyList<string> eventTypeNames)
    {
        var names = eventTypeNames
            .Select(LocalizeEventTypeName)
            .Take(3);
        var result = string.Join(", ", names);
        if (eventTypeNames.Count > 3)
            result += $" (+{eventTypeNames.Count - 3})";
        return result;
    }

    private string GetAllEventDisplayNames(IReadOnlyList<string> eventTypeNames) =>
        string.Join(", ", eventTypeNames.Select(LocalizeEventTypeName));

    private static string GetProviderIcon(NotificationRuleDto rule) =>
        string.Equals(rule.ProviderType, "Webhook", StringComparison.OrdinalIgnoreCase)
            ? Phosphor.WebhooksLogo
            : Phosphor.Bell;

    /// <summary>
    /// Host of the webhook address. The full address is not shown: it often carries a secret token.
    /// </summary>
    private static string? GetDestination(NotificationRuleDto rule)
    {
        try
        {
            using var doc = JsonDocument.Parse(rule.ProviderConfig);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("url", out var urlProp)
                && urlProp.ValueKind == JsonValueKind.String
                && Uri.TryCreate(urlProp.GetString()?.Trim(), UriKind.Absolute, out var uri)
                && !string.IsNullOrEmpty(uri.Host))
            {
                return uri.Host;
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private string GetScheduleSummary(NotificationRuleDto rule) =>
        rule.ScheduleWindows.Count == 0
            ? L["ScheduleAlways"]
            : string.Format(L["ScheduleWindowCount"], rule.ScheduleWindows.Count);

    private IReadOnlyList<string> GetEditBadges(NotificationRuleDto rule) =>
        rule.RuleFilter is { Items.Count: > 0 }
            ? [L["BadgeConditions"]]
            : [];

    private string LocalizeEventTypeName(string eventTypeName)
    {
        var descriptor = _availableEvents.FirstOrDefault(e => e.EventTypeName == eventTypeName);
        var key = descriptor is null
            ? "Event" + eventTypeName
            : (string.IsNullOrWhiteSpace(descriptor.DisplayNameKey)
                ? descriptor.DisplayName
                : descriptor.DisplayNameKey);

        var localized = EventL[key];
        if (!localized.ResourceNotFound)
            return localized.Value;

        return descriptor?.DisplayName ?? eventTypeName;
    }

    private async Task OnToggleEnabled(NotificationRuleDto rule, bool enabled)
    {
        try
        {
            await NotificationService.UpdateNotificationRuleAsync(rule.Id, new UpdateNotificationRuleRequest
            {
                Name = rule.Name,
                ProviderType = rule.ProviderType,
                PayloadFormat = rule.PayloadFormat,
                EventTypeNames = rule.EventTypeNames,
                ProviderConfig = rule.ProviderConfig,
                TitleTemplate = rule.TitleTemplate,
                BodyTemplate = rule.BodyTemplate,
                RawJsonTemplate = rule.RawJsonTemplate,
                RuleFilter = rule.RuleFilter,
                ScheduleWindows = rule.ScheduleWindows,
                CooldownSeconds = rule.CooldownSeconds,
                BatchDebounceSeconds = rule.BatchDebounceSeconds,
                IsEnabled = enabled
            });
            Snackbar.Add(enabled ? L["NotificationEnabled"] : L["NotificationDisabled"], K7Severity.Success);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task TestRule(NotificationRuleDto rule)
    {
        try
        {
            var result = await NotificationService.TestNotificationRuleAsync(rule.Id);
            if (result.Success)
            {
                Snackbar.Add(L["TestSuccess"], K7Severity.Success);
            }
            else
            {
                Snackbar.Add(string.Format(L["TestFailedWithError"], result.Error ?? "Unknown error"), K7Severity.Error);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenCreateDialog()
    {
        var parameters = new K7DialogParameters<EditNotificationRuleDialog>
        {
            { x => x.AvailableEvents, _availableEvents }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<EditNotificationRuleDialog>(L["CreateRule"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["RuleCreated"], K7Severity.Success);
            await ReloadAsync();
        }
    }

    private async Task OpenEditDialog(NotificationRuleDto rule)
    {
        var parameters = new K7DialogParameters<EditNotificationRuleDialog>
        {
            { x => x.ExistingRule, rule },
            { x => x.AvailableEvents, _availableEvents }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<EditNotificationRuleDialog>(L["EditRule"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["RuleUpdated"], K7Severity.Success);
            await ReloadAsync();
            StateHasChanged();
        }
    }

    private async Task ConfirmDelete(NotificationRuleDto rule)
    {
        var parameters = new K7DialogParameters<ConfirmDeleteNotificationRuleDialog>
        {
            { x => x.DisplayName, rule.Name }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<ConfirmDeleteNotificationRuleDialog>(L["ConfirmDeleteTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            try
            {
                await NotificationService.DeleteNotificationRuleAsync(rule.Id);
                Snackbar.Add(L["RuleDeleted"], K7Severity.Success);
                await ReloadAfterDeleteAsync([KeyOf(rule)]);
                StateHasChanged();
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
                    await NotificationService.DeleteNotificationRuleAsync(id);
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
}
