using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminUsersPanel
{
    [Inject] private IUserAdminService K7ServerService { get; set; } = default!;
    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IDeviceApiService DeviceService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;

    private const string BasePath = "/admin/users";

    private static readonly int[] _inactiveDays = [30, 90, 180];

    private ServerFeatureFlagsDto _flags = new();
    private Guid? _currentUserId;
    private HashSet<string> _onlineIdentityUserIds = new(StringComparer.Ordinal);
    private (Guid UserId, int Count)? _outdatedDevices;
    private List<UserDto> _guardians = [];

    /// <summary>User whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? UserId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => "admin.users";
    protected override JsonTypeInfo<AdminUsersFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminUsersFilterState;
    protected override AdminUsersFilterState DefaultFilters { get; } = new();

    /// <summary>The user from the address, or the one its fragment points at.</summary>
    protected override string? OpenKey => (UserId ?? ParseGuid(
        Navigation.ToAbsoluteUri(Navigation.Uri).Fragment.TrimStart('#')))?.ToString();

    protected override string KeyOf(UserDto item) => item.Id.ToString();

    protected override PagedListLoader<UserDto> CreateLoader(AdminUsersFilterState filters)
    {
        var request = new UsersPageRequest
        {
            Role = filters.Role,
            IsActive = filters.IsActive,
            InactiveDays = filters.InactiveDays,
            Search = filters.Search,
            Sort = filters.Sort
        };
        return new(
            async (number, size) => await K7ServerService.GetUsersPageAsync(request, number, size),
            KeyOf,
            users => Task.FromResult(UserListFilter.Apply(users, request, DateTimeOffset.UtcNow)));
    }

    protected override async Task<UserDto?> ReadItemAsync(string key) =>
        ParseGuid(key) is { } id ? (await ReadUsersAsync([id])).FirstOrDefault() : null;

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminUsersFilterState filters) => new Dictionary<string, string?>
    {
        ["role"] = filters.Role,
        ["active"] = filters.IsActive?.ToString(),
        ["inactive"] = filters.InactiveDays?.ToString(CultureInfo.InvariantCulture),
        ["sort"] = filters.Sort == default ? null : filters.Sort.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminUsersFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        NullIfBlank(query.GetValueOrDefault("role")),
        ParseBool(query.GetValueOrDefault("active")),
        ParseDays(query.GetValueOrDefault("inactive")),
        ParseEnum<UsersOrderingOption>(query.GetValueOrDefault("sort")) ?? default,
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminUsersFilterState filters) => filters.Search;

    protected override AdminUsersFilterState WithSearch(AdminUsersFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminUsersFilterState ClearFilters(AdminUsersFilterState filters) => new(Sort: filters.Sort);

    protected override bool CanSelect(UserDto item) => CanDeleteUser(item);

    protected override void OnSelectionFailed(Exception exception) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], exception.Message), K7Severity.Error);

    protected override Task LoadContextAsync() => Task.WhenAll(LoadFlagsAsync(), LoadCurrentUserAsync());

    protected override Task OnDetailChangedAsync(UserDto? item)
    {
        if (item is null)
            return Task.CompletedTask;

        // The sheet does not wait for its badges.
        _ = LoadBadgesAsync(item);
        return Task.CompletedTask;
    }

    protected override async Task OnInitializedAsync()
    {
        HubClient.OnlineUsersPresenceUpdated += OnOnlineUsersPresenceUpdated;
        HubClient.ConnectionStateChanged += OnHubConnectionStateChanged;

        await base.OnInitializedAsync();
        await JoinPresenceGroupAsync();
    }

    private static bool? ParseBool(string? value) => bool.TryParse(value, out var parsed) ? parsed : null;

    private static int? ParseDays(string? value) =>
        int.TryParse(value, CultureInfo.InvariantCulture, out var days) && _inactiveDays.Contains(days) ? days : null;

    /// <summary>An older server ignores the ids and sends everyone.</summary>
    private async Task<IReadOnlyList<UserDto>> ReadUsersAsync(IReadOnlyList<Guid> ids)
    {
        var request = new UsersPageRequest { Ids = ids };
        var page = await K7ServerService.GetUsersPageAsync(request, 1, Math.Max(1, ids.Count));
        return UserListFilter.Apply(page.Items ?? [], request, DateTimeOffset.UtcNow);
    }

    private async Task LoadCurrentUserAsync() =>
        _currentUserId = (await K7ServerService.GetCurrentUserAsync())?.Id;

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

    public override async ValueTask DisposeAsync()
    {
        HubClient.OnlineUsersPresenceUpdated -= OnOnlineUsersPresenceUpdated;
        HubClient.ConnectionStateChanged -= OnHubConnectionStateChanged;
        _ = LeavePresenceGroupAsync();
        await base.DisposeAsync();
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
            .Select(guardianUserId => _guardians.FirstOrDefault(u => u.Id == guardianUserId))
            .Where(guardian => guardian is not null)
            .Select(guardian => guardian!.DisplayName ?? guardian.UserName ?? guardian.Email ?? "-")
            .ToList();

    private void NavigateToPlaybackHistory(UserDto user) =>
        Navigation.NavigateTo($"/admin/playback-history?userId={user.Id}");

    private void NavigateToDevices(UserDto user) =>
        Navigation.NavigateTo($"/admin/devices?userId={user.Id}");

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

    /// <summary>What the sheet says of the devices and the guardians of the account.</summary>
    private async Task LoadBadgesAsync(UserDto user)
    {
        var devices = LoadOutdatedDevicesAsync(user);
        if (user.GuardianUserIds.Any(id => _guardians.All(g => g.Id != id)))
        {
            try
            {
                _guardians = [.. await ReadUsersAsync(user.GuardianUserIds)];
            }
            catch
            {
                // Only a badge.
            }
        }

        await devices;
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>Counts the outdated apps of the open account, once per account.</summary>
    private async Task LoadOutdatedDevicesAsync(UserDto user)
    {
        if (_outdatedDevices?.UserId == user.Id)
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
                _outdatedDevices = (user.Id, page.TotalCount.Value);
        }
        catch
        {
            // Only a badge.
        }
    }

    private async Task OnRoleChanged(UserDto user, string newRole)
    {
        try
        {
            await K7ServerService.UpdateUserRoleAsync(user.Id, new UpdateUserRoleRequest { Role = newRole });
            Snackbar.Add(string.Format(L["RoleUpdated"], GetUserName(user)), K7Severity.Success);
            await ReloadAsync();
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
            await ReloadAsync();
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
            await ReloadAsync();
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
            await ReloadAsync();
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
                await ReloadAsync();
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
                await ReloadAfterDeleteAsync([KeyOf(user)]);
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private bool CanDeleteUser(UserDto user) =>
        !user.IsGuest && user.Id != _currentUserId;

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (SelectedCount == 0 || SelectionBusy)
            return;

        var ids = SelectedKeys.Select(Guid.Parse).ToList();
        var count = ids.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        SelectionBusy = true;
        var failed = 0;
        var deleted = new List<Guid>();

        try
        {
            foreach (var id in ids)
            {
                try
                {
                    await K7ServerService.DeleteUserAsync(id);
                    deleted.Add(id);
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
        await ReloadAfterDeleteAsync([.. deleted.Select(id => id.ToString())]);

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
                await ReloadAsync();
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
                await ReloadAsync();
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
                await ReloadAsync();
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

    /// <summary>The accounts these dialogs choose from. Null, once said, when the server does not answer.</summary>
    private async Task<List<UserDto>?> ReadEveryoneAsync()
    {
        try
        {
            return await K7ServerService.GetUsersAsync();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return null;
        }
    }

    private async Task OpenGuardiansDialog(UserDto user)
    {
        if (await ReadEveryoneAsync() is not { } everyone)
            return;

        var parameters = new K7DialogParameters<AdminUserGuardiansDialog>
        {
            { x => x.User, user },
            { x => x.AllUsers, everyone }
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
                await ReloadAsync();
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
            await ReloadAsync();
        }
    }

    private async Task OpenMergeUserDialog(UserDto user)
    {
        if (await ReadEveryoneAsync() is not { } everyone)
            return;

        var parameters = new K7DialogParameters<MergeUserDialog>
        {
            { x => x.SourceUser, user },
            { x => x.AllUsers, everyone }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<MergeUserDialog>(L["MergeUserTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["UserMerged"], K7Severity.Success);
            await ReloadAfterDeleteAsync([KeyOf(user)]);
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
