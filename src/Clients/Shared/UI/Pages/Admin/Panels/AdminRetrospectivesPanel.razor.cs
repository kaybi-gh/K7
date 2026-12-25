using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// Public links of every member's retrospective, as a list with one sheet per link. An administrator
/// can revoke a link, not read the retrospective nor renew the link: only its owner can.
/// </summary>
public partial class AdminRetrospectivesPanel
{
    public const string BasePath = "/admin/retrospectives";

    private bool _flagsFailed;
    private bool _refreshing;
    private Guid? _busyId;
    private ServerFeatureFlagsDto _flags = new();
    private Dictionary<Guid, string> _userNames = [];
    private Task? _userNamesTask;

    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;

    /// <summary>The link whose sheet is open (its id, without dashes).</summary>
    [Parameter] public string? ItemKey { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.AdminRetrospectives;
    protected override JsonTypeInfo<AdminRetrospectivesFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminRetrospectivesFilterState;
    protected override AdminRetrospectivesFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => ItemKey;

    /// <summary>The address of the list filtered on the links of one account.</summary>
    public static string UserHref(Guid userId) => $"{BasePath}?userId={userId}";

    protected override string KeyOf(RetrospectiveLinkDto item) => item.Id.ToString("N");

    protected override PagedListLoader<RetrospectiveLinkDto> CreateLoader(AdminRetrospectivesFilterState filters)
    {
        var request = new RetrospectiveLinksPageRequest
        {
            UserId = filters.UserId,
            Status = filters.Status,
            Search = filters.Search,
            Sort = filters.Sort
        };
        return new(
            async (number, size) => await RetrospectiveService.GetRetrospectiveLinksPageAsync(request, number, size),
            KeyOf,
            async links =>
            {
                if (request.UserId is not null)
                    await LoadUserNamesAsync();
                return RetrospectiveLinkListFilter.Apply(
                    links, request, request.UserId is { } id ? _userNames.GetValueOrDefault(id) : null);
            });
    }

    // An older server sends its whole list here, the link among the others.
    protected override async Task<RetrospectiveLinkDto?> ReadItemAsync(string key)
    {
        if (ParseGuid(key) is not { } id)
            return null;

        var page = await RetrospectiveService.GetRetrospectiveLinksPageAsync(new RetrospectiveLinksPageRequest { Id = id }, 1, 1);
        return page.Items?.FirstOrDefault(link => link.Id == id);
    }

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminRetrospectivesFilterState filters) => new Dictionary<string, string?>
    {
        ["userId"] = filters.UserId?.ToString(),
        ["status"] = filters.Status?.ToString(),
        ["sort"] = filters.Sort == default ? null : filters.Sort.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminRetrospectivesFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseGuid(query.GetValueOrDefault("userId")),
        ParseEnum<RetrospectiveLinkStatus>(query.GetValueOrDefault("status")),
        ParseEnum<RetrospectiveLinksOrderingOption>(query.GetValueOrDefault("sort")) ?? default,
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminRetrospectivesFilterState filters) => filters.Search;

    protected override AdminRetrospectivesFilterState WithSearch(AdminRetrospectivesFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminRetrospectivesFilterState ClearFilters(AdminRetrospectivesFilterState filters) => new(Sort: filters.Sort);

    protected override async Task<bool> CanLoadAsync()
    {
        try
        {
            _flags = await ServerPreferences.GetServerFeatureFlagsAsync() ?? new ServerFeatureFlagsDto();
            _flagsFailed = false;
        }
        catch (HttpRequestException)
        {
            _flagsFailed = true;
        }

        return !_flagsFailed && _flags.RetrospectivesEnabled;
    }

    protected override Task LoadContextAsync() => LoadUserNamesAsync();

    private Task LoadUserNamesAsync() => _userNamesTask ??= ReadUserNamesAsync();

    private async Task ReadUserNamesAsync() => _userNames = await UserNames.LoadAsync(UserService, S);

    private async Task RefreshAsync()
    {
        if (_refreshing)
            return;

        _refreshing = true;
        try
        {
            if (await CanLoadAsync())
                await Task.WhenAll(ReloadAsync(), LoadContextAsync());
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RevokeAsync(RetrospectiveLinkDto link)
    {
        if (_busyId is not null)
            return;

        _busyId = link.Id;
        try
        {
            await RetrospectiveService.RevokeRetrospectiveLinkAsync(link.Id);
            Snackbar.Add(L["Revoked"], K7Severity.Success);
            await ReloadAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
        finally
        {
            _busyId = null;
        }
    }

    private string GetOwner(RetrospectiveLinkDto link) =>
        string.IsNullOrWhiteSpace(link.OwnerDisplayName) ? L["UnknownOwner"] : link.OwnerDisplayName;

    private string GetTitle(RetrospectiveLinkDto link) => $"{GetOwner(link)} - {GetPeriod(link)}";

    private string GetPeriod(RetrospectiveLinkDto link) =>
        IsCalendarYear(link)
            ? link.From.Year.ToString(CultureInfo.InvariantCulture)
            : string.Format(L["Period"], FormatDate(link.From), FormatDate(link.To));

    private string GetRowSubtitle(RetrospectiveLinkDto link)
    {
        var expiry = link.ExpiresAt is { } expiresAt
            ? string.Format(L["Expires"], FormatDate(expiresAt))
            : L["NoExpiry"];

        return $"{expiry} - {string.Format(L["OpenedCount"], link.AccessCount)}";
    }

    private string GetStatusLabel(RetrospectiveLinkStatus status) => status switch
    {
        RetrospectiveLinkStatus.Active => L["StatusActive"],
        RetrospectiveLinkStatus.Expired => L["StatusExpired"],
        _ => L["StatusRevoked"]
    };

    private static string GetStatusColor(RetrospectiveLinkStatus status) => status switch
    {
        RetrospectiveLinkStatus.Active => "success",
        RetrospectiveLinkStatus.Revoked => "error",
        _ => "default"
    };

    private static bool IsCalendarYear(RetrospectiveLinkDto link) =>
        link.From.Year == link.To.Year
        && link.From is { Month: 1, Day: 1 }
        && link.To is { Month: 12, Day: 31 };

    private static string FormatDate(DateOnly date) => date.ToString("d", CultureInfo.CurrentCulture);

    private static string FormatDate(DateTimeOffset date) => FormatDate(DateOnly.FromDateTime(date.LocalDateTime));
}
