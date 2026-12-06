using System.Globalization;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Retrospectives;

public partial class RetrospectiveLinkList
{
    private Guid? _busyId;

    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<RetrospectiveLinkDto> Links { get; set; } = [];

    /// <summary>Administrators: name the owner of each link.</summary>
    [Parameter] public bool ShowOwner { get; set; }

    /// <summary>Raised after a link was revoked: the parent loads the list again.</summary>
    [Parameter] public EventCallback OnChanged { get; set; }

    /// <summary>
    /// When set, an active link can be given a new address (the old one stops opening).
    /// Raised with that new address, which is the only time it can be read.
    /// </summary>
    [Parameter] public EventCallback<RetrospectiveLinkCreatedDto> OnRenewed { get; set; }

    private string GetTitle(RetrospectiveLinkDto link)
    {
        var period = IsCalendarYear(link)
            ? link.From.Year.ToString(CultureInfo.InvariantCulture)
            : string.Format(L["Period"], FormatDate(link.From), FormatDate(link.To));

        return ShowOwner && !string.IsNullOrWhiteSpace(link.OwnerDisplayName)
            ? $"{link.OwnerDisplayName} - {period}"
            : period;
    }

    private string GetSubtitle(RetrospectiveLinkDto link)
    {
        var expiry = link.ExpiresAt is { } expiresAt
            ? string.Format(L["Expires"], FormatDate(DateOnly.FromDateTime(expiresAt.LocalDateTime)))
            : L["NoExpiry"];

        return $"{expiry} - {string.Format(L["Opened"], link.AccessCount)}";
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

    private async Task RenewAsync(RetrospectiveLinkDto link)
    {
        if (_busyId is not null)
            return;

        _busyId = link.Id;
        try
        {
            var renewed = await RetrospectiveService.RegenerateRetrospectiveLinkAsync(link.Id);
            await OnRenewed.InvokeAsync(renewed);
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

    private async Task RevokeAsync(RetrospectiveLinkDto link)
    {
        if (_busyId is not null)
            return;

        _busyId = link.Id;
        try
        {
            await RetrospectiveService.RevokeRetrospectiveLinkAsync(link.Id);
            Snackbar.Add(L["Revoked"], K7Severity.Success);
            await OnChanged.InvokeAsync();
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
}
