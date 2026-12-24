using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminUsersPanel : IAsyncDisposable
{
    [Inject] private IUserAdminService K7ServerService { get; set; } = default!;
    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IDeviceApiService DeviceService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    private const string BasePath = "/admin/users";

    private ServerFeatureFlagsDto _flags = new();
    private bool _isLoading = true;
    private List<UserDto> _users = [];
    private string _search = "";
    private Guid? _currentUserId;
    private Guid? _highlightedUserId;
    private bool _shouldScrollToHighlighted;
    private HashSet<string> _onlineIdentityUserIds = new(StringComparer.Ordinal);
    private (Guid UserId, int Count)? _outdatedDevices;
    private bool _selectionMode;
    private bool _deleting;
    private readonly HashSet<Guid> _selectedIds = [];
    private SelectionModeKeyboardBinder? _selectionKeys;

    /// <summary>User whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? UserId { get; set; }

    private List<UserDto> FilteredUsers
    {
        get
        {
            var search = _search.Trim();
            if (search.Length == 0)
                return _users;

            return _users
                .Where(u => (GetUserName(u)?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (u.Email?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }
    }

    /// <summary>The user from the address, else the one a link pointed at, else the first of the list.</summary>
    private UserDto? SelectedUser =>
        _users.FirstOrDefault(u => u.Id == UserId)
        ?? _users.FirstOrDefault(u => u.Id == _highlightedUserId)
        ?? FilteredUsers.FirstOrDefault();

    private bool IsUserOpen => UserId is not null && _users.Any(u => u.Id == UserId);

    private int SelectedCount => _selectedIds.Count;
    private IEnumerable<UserDto> SelectableUsers => _users.Where(CanDeleteUser);
    private bool HasSelectableUsers => SelectableUsers.Any();
    private bool AllSelected
    {
        get
        {
            var selectable = SelectableUsers.ToList();
            return selectable.Count > 0 && _selectedIds.Count == selectable.Count;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _selectionKeys = new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSelectionSelectAll));

        HubClient.OnlineUsersPresenceUpdated += OnOnlineUsersPresenceUpdated;
        HubClient.ConnectionStateChanged += OnHubConnectionStateChanged;

        await Task.WhenAll(LoadData(), LoadFlagsAsync());
        ParseFragment();
        await JoinPresenceGroupAsync();
    }

    /// <summary>Best effort: without them the sheet leaves out the links to the features that may be off.</summary>
    private async Task LoadFlagsAsync()
    {
        try
        {
            _flags = await ServerPreferences.GetServerFeatureFlagsAsync() ?? new ServerFeatureFlagsDto();
        }
        catch
        {
            _flags = new ServerFeatureFlagsDto();
        }
    }

    public async ValueTask DisposeAsync()
    {
        HubClient.OnlineUsersPresenceUpdated -= OnOnlineUsersPresenceUpdated;
        HubClient.ConnectionStateChanged -= OnHubConnectionStateChanged;
        _ = LeavePresenceGroupAsync();

        if (_selectionKeys is not null)
            await _selectionKeys.DisposeAsync();
    }

    private async Task LeavePresenceGroupAsync()
    {
        try
        {
            await HubClient.LeaveAdminStreamsGroupAsync(this);
        }
        catch
        {
        }
    }

    private async Task JoinPresenceGroupAsync()
    {
        try
        {
            await HubClient.JoinAdminStreamsGroupAsync(this);
        }
        catch
        {
        }
    }

    private void OnHubConnectionStateChanged(HubConnectionState state)
    {
        if (state == HubConnectionState.Connected)
            _ = JoinPresenceGroupAsync();
    }

    private void OnOnlineUsersPresenceUpdated(OnlineUsersPresenceDto presence)
    {
        _onlineIdentityUserIds = presence.IdentityUserIds.ToHashSet(StringComparer.Ordinal);
        InvokeAsync(StateHasChanged);
    }

    private bool IsUserOnline(UserDto user) =>
        !string.IsNullOrEmpty(user.IdentityUserId) && _onlineIdentityUserIds.Contains(user.IdentityUserId);

    private string GetPresenceBadgeClass(UserDto user) =>
        IsUserOnline(user) ? "connected" : "offline";

    private string GetPresenceTitle(UserDto user) =>
        IsUserOnline(user) ? L["UserOnline"] : L["UserOffline"];

    /// <summary>The built-in accounts get a localized name.</summary>
    private string? GetUserName(UserDto user) =>
        SystemUserLabel.ForUser(user, S) ?? user.UserName;

    private bool IsCurrentUser(UserDto user) =>
        _currentUserId is not null && user.Id == _currentUserId;

    private IReadOnlyList<string> GetCapabilityBadges(UserDto user) =>
        user.CapabilityOverrides.Count > 0
            ? [string.Format(L["BadgeCustomized"], user.CapabilityOverrides.Count)]
            : [];

    private IReadOnlyList<string> GetLibraryBadges(UserDto user)
    {
        var blocked = user.LibraryExclusions.Count(e => e.IsAdminExcluded);
        return blocked > 0 ? [string.Format(L["BadgeLibrariesBlocked"], blocked)] : [];
    }

    private static IReadOnlyList<string> GetHiddenMediaBadges(UserDto user)
    {
        var hidden = user.MediaExclusions.Count(e => e.IsAdminExcluded);
        return hidden > 0 ? [hidden.ToString()] : [];
    }

    private IReadOnlyList<string> GetRestrictionBadges(UserDto user)
    {
        var badges = new List<string>(2);
        if (user.ContentRestrictionProfileId is not null)
            badges.Add(L["BadgeProfileApplied"]);
        if (user.AgeRestrictionEnabled)
            badges.Add(L["BadgeAgeLimit"]);
        return badges;
    }

    private static bool IsManaged(UserDto user) => user.GuardianUserIds.Count > 0;

    private IReadOnlyList<string> GetGuardianBadges(UserDto user) =>
        user.GuardianUserIds
            .Select(guardianUserId => _users.FirstOrDefault(u => u.Id == guardianUserId))
            .Where(guardian => guardian is not null)
            .Select(guardian => guardian!.DisplayName ?? guardian.UserName ?? guardian.Email ?? "-")
            .ToList();

    private void NavigateToPlaybackHistory(UserDto user) =>
        NavigationManager.NavigateTo($"/admin/playback-history?userId={user.Id}");

    private void NavigateToDevices(UserDto user) =>
        NavigationManager.NavigateTo($"/admin/devices?userId={user.Id}");

    private IReadOnlyList<string> GetDeviceBadges(UserDto user) =>
        _outdatedDevices is { } outdated && outdated.UserId == user.Id && outdated.Count > 0
            ? [string.Format(L["BadgeOutdated"], outdated.Count)]
            : [];

    /// <summary>Email, then when the account was last here unless it is online now.</summary>
    private string GetRowSummary(UserDto user)
    {
        var email = user.Email ?? "-";
        return user.LastSeen is { } lastSeen && !IsUserOnline(user)
            ? $"{email} - {lastSeen.LocalDateTime:g}"
            : email;
    }

    /// <summary>Counts the outdated apps of the open account, once per account.</summary>
    private async Task LoadOutdatedDevicesAsync()
    {
        if (SelectedUser is not { } user || _outdatedDevices?.UserId == user.Id)
            return;

        _outdatedDevices = (user.Id, 0);
        try
        {
            var page = await DeviceService.GetDevicesAsync(new GetDevicesQuery
            {
                UserIds = [user.Id],
                OutdatedOnly = true,
                Compact = true,
                PageSize = 1
            });
            // A server that ignores the filter counts every device.
            if (page is { FilteredByServer: true, TotalCount: > 0 } && _outdatedDevices?.UserId == user.Id)
            {
                _outdatedDevices = (user.Id, page.TotalCount.Value);
                StateHasChanged();
            }
        }
        catch
        {
            // Only a badge.
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await LoadOutdatedDevicesAsync();

        if (_shouldScrollToHighlighted && _highlightedUserId is not null)
        {
            _shouldScrollToHighlighted = false;
            await JSRuntime.InvokeVoidAsync("K7.scrollToElement", $"user-{_highlightedUserId}");
        }
    }

    private void ParseFragment()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        var fragment = uri.Fragment.TrimStart('#');
        if (Guid.TryParse(fragment, out var userId) && _users.Any(u => u.Id == userId))
        {
            _highlightedUserId = userId;
            _shouldScrollToHighlighted = true;
        }
    }

    private async Task LoadData()
    {
        _isLoading = true;
        try
        {
            _users = await K7ServerService.GetUsersAsync();
            if (_currentUserId is null)
            {
                var me = await K7ServerService.GetCurrentUserAsync();
                _currentUserId = me?.Id;
            }
        }
        catch
        {
            _users = [];
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OnRoleChanged(UserDto user, string newRole)
    {
        try
        {
            await K7ServerService.UpdateUserRoleAsync(user.Id, new UpdateUserRoleRequest { Role = newRole });
            Snackbar.Add(string.Format(L["RoleUpdated"], GetUserName(user)), K7Severity.Success);
            await LoadData();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task UnlockAsync(UserDto user)
    {
        try
        {
            await K7ServerService.UnlockUserAsync(user.Id);
            var label = GetUserName(user) ?? user.Email;
            Snackbar.Add(string.Format(L["UserUnlocked"], label), K7Severity.Success);
            await LoadData();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task SignOutSessionsAsync(UserDto user)
    {
        var label = GetUserName(user) ?? user.Email ?? L["DeleteFallbackName"];
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["SignOutSessionsTitle"],
            string.Format(L["SignOutSessionsConfirm"], label),
            yesText: L["ActionSignOutSessions"],
            cancelText: S["Cancel"]);
        if (confirmed != true)
            return;

        try
        {
            await K7ServerService.RevokeUserSessionsAsync(user.Id);
            Snackbar.Add(string.Format(L["SignOutSessionsDone"], label), K7Severity.Success);
            await LoadData();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OnToggleActive(UserDto user, bool isActive)
    {
        try
        {
            await K7ServerService.ToggleUserActiveAsync(user.Id, isActive);
            var label = GetUserName(user) ?? user.Email;
            Snackbar.Add(isActive ? string.Format(L["UserActivated"], label) : string.Format(L["UserDeactivated"], label), K7Severity.Success);
            await LoadData();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenCapabilitiesDialog(UserDto user)
    {
        var allCapabilities = Enum.GetValues<Capability>();
        var defaultCaps = DefaultCapabilities.ForRole(user.Role);

        var overrides = user.CapabilityOverrides
            .ToDictionary(o => o.Capability, o => o.Enabled);

        var parameters = new K7DialogParameters<AdminUserCapabilitiesDialog>
        {
            { x => x.Role, user.Role },
            { x => x.Overrides, overrides }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserCapabilitiesDialog>(L["CapabilitiesTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: Dictionary<Capability, bool> newOverrides })
        {
            var request = new UpdateUserCapabilitiesRequest
            {
                Overrides = newOverrides
                    .Select(kv => new CapabilityOverrideDto { Capability = kv.Key, Enabled = kv.Value })
                    .ToList()
            };

            try
            {
                await K7ServerService.UpdateUserCapabilitiesAsync(user.Id, request);
                Snackbar.Add(L["CapabilitiesUpdated"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task ConfirmDelete(UserDto user)
    {
        var parameters = new K7DialogParameters<ConfirmDeleteUserDialog>
        {
            { x => x.DisplayName, GetUserName(user) ?? user.Email ?? L["DeleteFallbackName"] }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<ConfirmDeleteUserDialog>(L["DeleteUserTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            try
            {
                await K7ServerService.DeleteUserAsync(user.Id);
                Snackbar.Add(L["UserDeleted"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private bool CanDeleteUser(UserDto user) =>
        !user.IsGuest && user.Id != _currentUserId;

    private void EnterSelectionMode()
    {
        _selectionMode = true;
        _selectedIds.Clear();
        _ = _selectionKeys?.SetEnabledAsync(true);
    }

    private void ExitSelectionMode()
    {
        if (!_selectionMode)
            return;

        _selectionMode = false;
        _selectedIds.Clear();
        _ = _selectionKeys?.SetEnabledAsync(false);
    }

    private void ToggleSelection(Guid id)
    {
        var user = _users.FirstOrDefault(u => u.Id == id);
        if (user is null || !CanDeleteUser(user))
            return;

        if (!_selectedIds.Remove(id))
            _selectedIds.Add(id);
    }

    private void ToggleSelectAll()
    {
        if (AllSelected)
            _selectedIds.Clear();
        else
            SelectAll();
    }

    private void SelectAll()
    {
        _selectedIds.Clear();
        foreach (var user in SelectableUsers)
            _selectedIds.Add(user.Id);
    }

    private void OnSelectionEscape()
    {
        if (_deleting)
            return;

        ExitSelectionMode();
    }

    private void OnSelectionSelectAll()
    {
        if (!_selectionMode || _deleting)
            return;

        SelectAll();
        StateHasChanged();
    }

    private bool IsSelected(Guid id) => _selectedIds.Contains(id);

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (_selectedIds.Count == 0 || _deleting)
            return;

        var count = _selectedIds.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        _deleting = true;
        var failed = 0;

        try
        {
            foreach (var id in _selectedIds.ToList())
            {
                try
                {
                    await K7ServerService.DeleteUserAsync(id);
                }
                catch
                {
                    failed++;
                }
            }
        }
        finally
        {
            _deleting = false;
        }

        ExitSelectionMode();
        await LoadData();

        if (failed == 0)
            Snackbar.Add(string.Format(L["DeleteSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["DeleteSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["DeleteSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }

    private async Task OpenLibraryExclusionsDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<AdminUserLibraryExclusionsDialog>
        {
            { x => x.ExcludedLibraryIds, user.LibraryExclusions.Where(e => e.IsAdminExcluded).Select(e => e.LibraryId).ToList() }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserLibraryExclusionsDialog>(L["LibraryAccessTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: List<Guid> newExclusions })
        {
            var request = new UpdateUserLibraryExclusionsRequest
            {
                ExcludedLibraryIds = newExclusions
            };

            try
            {
                await K7ServerService.UpdateUserLibraryExclusionsAsync(user.Id, request);
                Snackbar.Add(L["LibraryAccessUpdated"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task OpenMediaExclusionsDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<AdminUserMediaExclusionsDialog>
        {
            { x => x.ExcludedMediaIds, user.MediaExclusions.Where(e => e.IsAdminExcluded).Select(e => e.MediaId).ToList() }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserMediaExclusionsDialog>(L["HiddenMediaTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: List<Guid> newExclusions })
        {
            var request = new UpdateUserMediaExclusionsRequest
            {
                ExcludedMediaIds = newExclusions
            };

            try
            {
                await K7ServerService.UpdateUserMediaExclusionsAsync(user.Id, request);
                Snackbar.Add(L["HiddenMediaUpdated"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task OpenRestrictionProfileDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<AdminUserRestrictionProfileDialog>
        {
            { x => x.CurrentProfileId, user.ContentRestrictionProfileId },
            { x => x.CurrentAgeRestrictionEnabled, user.AgeRestrictionEnabled },
            { x => x.CurrentDateOfBirth, user.DateOfBirth },
            { x => x.CurrentHideUnratedTitles, user.HideUnratedTitles }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserRestrictionProfileDialog>(L["RestrictionProfileTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: UserRestrictionAssignmentResult assignment })
        {
            try
            {
                await K7ServerService.AssignContentRestrictionProfileAsync(user.Id, assignment.ProfileId);
                await K7ServerService.UpdateUserAgeRestrictionAsync(user.Id, new UpdateAgeRestrictionRequest
                {
                    Enabled = assignment.AgeRestrictionEnabled,
                    DateOfBirth = assignment.DateOfBirth,
                    HideUnratedTitles = assignment.HideUnratedTitles
                });
                Snackbar.Add(L["RestrictionProfileUpdated"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task OpenSettingsDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<AdminUserSettingsDialog> { { x => x.UserId, user.Id } };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraLarge, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AdminUserSettingsDialog>(L["ActionSettings"], parameters, options);
    }

    private async Task OpenGuardiansDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<AdminUserGuardiansDialog>
        {
            { x => x.User, user },
            { x => x.AllUsers, _users }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<AdminUserGuardiansDialog>(L["GuardiansTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: List<Guid> guardianUserIds })
        {
            try
            {
                await K7ServerService.UpdateUserGuardiansAsync(user.Id, new UpdateUserGuardiansRequest
                {
                    GuardianUserIds = guardianUserIds
                });
                Snackbar.Add(L["GuardiansUpdated"], K7Severity.Success);
                await LoadData();
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private async Task OpenCreateUserDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<CreateUserDialog>(L["CreateUserTitle"], null, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: UserDto createdUser })
        {
            Snackbar.Add(string.Format(L["UserCreated"], createdUser.UserName), K7Severity.Success);
            await LoadData();
        }
    }

    private async Task OpenMergeUserDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<MergeUserDialog>
        {
            { x => x.SourceUser, user },
            { x => x.AllUsers, _users }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<MergeUserDialog>(L["MergeUserTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["UserMerged"], K7Severity.Success);
            await LoadData();
        }
    }

    private async Task OpenResetPasswordDialog(UserDto user)
    {
        var parameters = new K7DialogParameters<ResetPasswordDialog>
        {
            { x => x.User, user }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<ResetPasswordDialog>(L["ResetPasswordTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(string.Format(L["PasswordReset"], GetUserName(user)), K7Severity.Success);
        }
    }
}
