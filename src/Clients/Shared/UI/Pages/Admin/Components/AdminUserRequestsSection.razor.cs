using System.Globalization;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// Discover and the requests of one account in its admin sheet: how many requests it made, with
/// a link to the queue filtered on it, and a link to the kinds of Discover it sees and to its
/// quotas and rights apart from the server, edited in <see cref="AdminUserRequestsDialog"/> and
/// saved when the dialog is saved. Nothing shows while Discover, requests and problem reports
/// are all off on the server, or when the server cannot say.
/// </summary>
public partial class AdminUserRequestsSection
{
    private AdminUserMediaRequestsDto? _data;
    private Guid? _loadedFor;
    private int _loadVersion;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Parameter, EditorRequired] public Guid UserId { get; set; }

    /// <summary>An administrator has no quota, every right and every kind of Discover: the section only links to the queue.</summary>
    [Parameter] public bool IsAdministrator { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (_loadedFor == UserId)
            return;

        _loadedFor = UserId;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        // Another account may be opened while one is read: only the latest answer is shown.
        var version = ++_loadVersion;
        _data = null;
        try
        {
            var data = await Discovery.GetUserMediaRequestPolicyAsync(UserId);
            if (version == _loadVersion)
                _data = data;
        }
        catch (Exception)
        {
            // The section is an extra of the sheet: a server that fails leaves it out.
            if (version == _loadVersion)
                _data = null;
        }
    }

    /// <summary>The dialog has something to set: a kind of Discover the server suggests, or requests.</summary>
    private static bool Configurable(AdminUserMediaRequestsDto data) =>
        data.RequestsEnabled || data.SuggestedDiscoverRights.Count > 0;

    /// <summary>What the queue filtered on the account lists: its requests and the problems it reported.</summary>
    private static IReadOnlyList<string> CountBadges(AdminUserMediaRequestsDto data) =>
        [(data.RequestCount + data.IssueCount).ToString(CultureInfo.CurrentCulture)];

    private void OpenQueue() => Navigation.NavigateTo(AdminMediaRequestsPanel.RequesterHref(UserId));

    /// <summary>Opens the kinds of Discover, the quotas and the rights of the account, and saves what the dialog gives back.</summary>
    private async Task ConfigureAsync()
    {
        if (_data is not { } data || _saving)
            return;

        var parameters = new K7DialogParameters<AdminUserRequestsDialog> { { x => x.Data, data } };
        // As wide as the other admin dialogs of settings in tabs (a library group, a restriction profile).
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserRequestsDialog>(L["Configure"], parameters, options);
        var result = await dialog.Result;
        if (result is not { Canceled: false, Data: UserMediaRequestPolicyDto policy })
            return;

        _saving = true;
        try
        {
            await Discovery.UpdateUserMediaRequestPolicyAsync(UserId, policy);
            if (_loadedFor == UserId && ReferenceEquals(_data, data))
                _data = data with { Policy = policy };
            Snackbar.Add(L["Saved"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(L["SaveFailed"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
