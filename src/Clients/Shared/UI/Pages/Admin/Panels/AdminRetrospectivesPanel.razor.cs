using System.Globalization;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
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

    private bool _loading = true;
    private bool _loadFailed;
    private bool _refreshing;
    private Guid? _busyId;
    private ServerFeatureFlagsDto _flags = new();
    private IReadOnlyList<RetrospectiveLinkDto> _links = [];
    private string _search = "";
    private string _statusFilter = "";

    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>The link whose sheet is open (its id, without dashes).</summary>
    [Parameter] public string? ItemKey { get; set; }

    private bool IsItemOpen => ItemKey is not null && _links.Any(link => Key(link) == ItemKey);

    private List<RetrospectiveLinkDto> FilteredLinks =>
        _links
            .Where(link => _statusFilter == "" || link.Status.ToString() == _statusFilter)
            .Where(link => _search.Trim() is var search
                && (search == ""
                    || GetOwner(link).Contains(search, StringComparison.CurrentCultureIgnoreCase)
                    || GetPeriod(link).Contains(search, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
        _loading = false;
    }

    private async Task RefreshAsync()
    {
        if (_refreshing)
            return;

        _refreshing = true;
        try
        {
            await LoadAsync();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            _flags = await ServerPreferences.GetServerFeatureFlagsAsync() ?? new ServerFeatureFlagsDto();
            _links = _flags.RetrospectivesEnabled
                ? await RetrospectiveService.GetRetrospectiveLinksAsync(all: true)
                : [];
            _loadFailed = false;
        }
        catch (HttpRequestException)
        {
            _loadFailed = true;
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
            await LoadAsync();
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

    private RetrospectiveLinkDto? GetSelected(List<RetrospectiveLinkDto> filtered) =>
        _links.FirstOrDefault(link => Key(link) == ItemKey) ?? filtered.FirstOrDefault();

    private static string Key(RetrospectiveLinkDto link) => link.Id.ToString("N");

    private static string GetHref(RetrospectiveLinkDto link) => $"{BasePath}/{Key(link)}";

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
