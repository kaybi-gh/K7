using System.Security.Claims;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Extensions;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsAccountPage
{
    private const long MaxAvatarSize = 2 * 1024 * 1024;
    private const string BasePath = "/settings/account";
    private const string AuthenticationPath = BasePath + "/" + AccountSections.Authentication;

    private string? _renderedSection;

    private Guid? _currentUserId;
    private string? _identityUserId;

    // Avatar
    private readonly string _avatarFileInputId = $"k7-avatar-{Guid.NewGuid():N}";
    private string? _avatarUrl;
    private string _avatarLetter = "";
    private string? _avatarError;
    private InputFile? _fileInput;

    // Profile
    private string? _displayName;
    private string? _originalDisplayName;
    private string? _profileSuccess;
    private string? _profileError;

    // Email
    private string? _email;
    private string? _newEmail;
    private string? _emailPassword;
    private string? _emailError;
    private string? _emailSuccess;

    // Password
    private bool _hasPassword;
    private bool _canRemovePassword;
    private bool _localSignInEnabled = true;
    private string? _passwordError;
    private string? _passwordSuccess;

    // PIN
    private bool _hasPin;
    private string? _pinError;
    private string? _pinSuccess;

    // Two-Factor
    private bool _twoFactorEnabled;
    private int _recoveryCodesLeft;
    private TwoFactorSetupDto? _twoFactorSetup;
    private string? _verifyCode;
    private List<string> _recoveryCodes = [];
    private string? _twoFactorError;
    private string? _twoFactorSuccess;
    private string? _qrRenderedUri;

    // Login Methods
    private LoginMethodsDto? _loginMethods;
    private string? _loginMethodsError;
    private bool _canShowLinkOidc;

    // Delete
    private string? _deleteError;

    // Sessions
    private List<DeviceDto> _sessions = [];
    private string? _sessionsError;
    private bool _sessionsBusy;
    private bool _sessionSelectionMode;
    private readonly HashSet<Guid> _selectedSessionIds = [];
    private SelectionModeKeyboardBinder? _sessionSelectionKeys;
    private Guid? _currentDeviceId;

    private bool _isGuest;

    [Parameter] public string? Section { get; set; }

    [SupplyParameterFromQuery(Name = "oidcLink")]
    private string? OidcLinkResult { get; set; }

    private bool HasLoginMethods =>
        _loginMethods is not null && (_loginMethods.ExternalLogins.Count > 0 || _canShowLinkOidc);

    private IReadOnlyList<SettingsSection> Sections =>
    [
        new(AccountSections.Profile, Phosphor.User, L["SectionProfile"],
            _hasPassword ? L["ProfileDescriptionWithEmail"] : L["ProfileDescription"]),
        new(AccountSections.Authentication, Phosphor.ShieldCheck, L["SectionAuthentication"], L["AuthenticationDescription"]),
        new(AccountSections.Sessions, Phosphor.Devices, L["SectionSessions"], L["SessionsDescription"]),
        new(AccountSections.Preferences, Phosphor.UserGear, L["SectionPreferences"], L["PreferencesDescription"]),
        new(AccountSections.Danger, Phosphor.Warning, L["DangerZone"], L["DangerDescription"])
    ];

    private bool IsSectionOpen => Sections.Any(section => section.Key == Section);

    private string ActiveSection => IsSectionOpen ? Section! : AccountSections.Profile;

    // Authentication holds two panels: Security here, login methods as the extra one.
    private string ActiveSectionTitle
    {
        get
        {
            if (ActiveSection == AccountSections.Authentication)
                return L["SectionSecurity"];

            if (ActiveSection == AccountSections.Sessions && _sessionSelectionMode)
                return string.Format(L["SelectedCount"], _selectedSessionIds.Count);

            return Sections.First(section => section.Key == ActiveSection).Title;
        }
    }

    // Every session except the one in use: this device stays signed in.
    private List<DeviceDto> SelectableSessions => _sessions.Where(device => !IsCurrentDevice(device)).ToList();

    private bool AllSessionsSelected =>
        _selectedSessionIds.Count > 0 && _selectedSessionIds.Count == SelectableSessions.Count;

    protected override void OnParametersSet()
    {
        // The QR node is rebuilt empty when the security section is shown again.
        if (_renderedSection != ActiveSection)
        {
            _renderedSection = ActiveSection;
            _qrRenderedUri = null;
            ExitSessionSelection();
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _sessionSelectionKeys = new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSessionSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSessionSelectionSelectAll));

        var me = await UserService.GetCurrentUserAsync();
        if (me is not null)
        {
            _currentUserId = me.Id;
            _displayName = me.DisplayName ?? me.UserName;
            _originalDisplayName = _displayName;
            _avatarUrl = me.AvatarUrl;
            _avatarLetter = GetLetter(me.DisplayName, me.UserName);
            _hasPin = me.HasPin;
            _email = me.Email;
            _newEmail = me.Email ?? "";
            _isGuest = me.IsGuest;
        }

#pragma warning disable BL0013 // One-shot identity read while the page loads, not a live auth view.
        var authState = await AuthenticationStateProvider.GetAuthenticationStateAsync();
#pragma warning restore BL0013
        _identityUserId = authState.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                          ?? authState.User.FindFirst("sub")?.Value;

        if (_isGuest)
        {
            NavigationManager.NavigateTo(InterfaceSettingsSections.SettingsBasePath, replace: true);
            return;
        }

        if (Guid.TryParse(DeviceService.GetDeviceId(), out var currentDeviceId))
            _currentDeviceId = currentDeviceId;

        await LoadLoginMethodsAsync();
        await LoadSessionsAsync();
        await HandleOidcLinkResultAsync();
    }

    private static class AccountSections
    {
        public const string Profile = "profile";
        public const string Authentication = "authentication";
        public const string Sessions = "sessions";
        public const string Preferences = "preferences";
        public const string Danger = "danger";
    }

    /// <summary>Everything the account chose, next to the server. Goes to the setting picked in the dialog.</summary>
    private async Task OpenDifferencesAsync()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraLarge, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<SettingOverridesDialog>(L["Differences"], new K7DialogParameters<SettingOverridesDialog>(), options);
        if (await dialog.Result is { Canceled: false, Data: string href })
            NavigationManager.NavigateTo(href);
    }

    private bool IsCurrentDevice(DeviceDto device) =>
        _currentDeviceId is not null && device.Id == _currentDeviceId;

    private async Task LoadSessionsAsync()
    {
        if (_currentUserId is null)
            return;

        try
        {
            var page = await DeviceApi.GetDevicesAsync(new GetDevicesQuery
            {
                UserIds = [_currentUserId.Value],
                OrderBy = [DevicesOrderingOption.LastSeenDesc],
                PageNumber = 1,
                PageSize = 50
            });
            _sessions = page?.Items?.ToList() ?? [];
            _sessionsError = null;
        }
        catch (Exception ex)
        {
            _sessionsError = ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_sessionSelectionKeys is not null)
            await _sessionSelectionKeys.DisposeAsync();
    }

    private static string GetSessionName(DeviceDto device) => device.DeviceName ?? device.ClientType.ToString();

    private bool IsSessionSelected(Guid id) => _selectedSessionIds.Contains(id);

    private void EnterSessionSelection()
    {
        _sessionSelectionMode = true;
        _selectedSessionIds.Clear();
        _ = _sessionSelectionKeys?.SetEnabledAsync(true);
    }

    private void ExitSessionSelection()
    {
        if (!_sessionSelectionMode)
            return;

        _sessionSelectionMode = false;
        _selectedSessionIds.Clear();
        _ = _sessionSelectionKeys?.SetEnabledAsync(false);
    }

    private void ToggleSessionSelection(Guid id)
    {
        if (!_selectedSessionIds.Remove(id))
            _selectedSessionIds.Add(id);
    }

    private void ToggleSelectAllSessions()
    {
        if (AllSessionsSelected)
        {
            _selectedSessionIds.Clear();
            return;
        }

        SelectAllSessions();
    }

    private void SelectAllSessions()
    {
        _selectedSessionIds.Clear();
        foreach (var device in SelectableSessions)
            _selectedSessionIds.Add(device.Id);
    }

    private void OnSessionSelectionEscape()
    {
        if (_sessionsBusy)
            return;

        ExitSessionSelection();
        StateHasChanged();
    }

    private void OnSessionSelectionSelectAll()
    {
        if (!_sessionSelectionMode || _sessionsBusy)
            return;

        SelectAllSessions();
        StateHasChanged();
    }

    private async Task SignOutSelectedAsync()
    {
        if (_selectedSessionIds.Count == 0 || _sessionsBusy)
            return;

        var count = _selectedSessionIds.Count;
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["SignOutSelectedTitle"],
            string.Format(L["SignOutSelectedConfirm"], count),
            yesText: L["SignOutSelected"],
            cancelText: S["Cancel"]);
        if (confirmed != true)
            return;

        _sessionsBusy = true;
        var failed = 0;
        try
        {
            foreach (var id in _selectedSessionIds.ToList())
            {
                try
                {
                    await DeviceApi.DeleteDeviceAsync(id);
                }
                catch (HttpRequestException)
                {
                    failed++;
                }
            }
        }
        finally
        {
            _sessionsBusy = false;
        }

        ExitSessionSelection();
        await LoadSessionsAsync();

        if (failed == 0)
            Snackbar.Add(string.Format(L["SignOutSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["SignOutSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["SignOutSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }

    private async Task SignOutDeviceAsync(DeviceDto device)
    {
        var name = GetSessionName(device);
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["SignOutDeviceTitle"],
            string.Format(L["SignOutDeviceConfirm"], name),
            yesText: L["SignOutDevice"],
            cancelText: S["Cancel"]);
        if (confirmed != true)
            return;

        _sessionsBusy = true;
        try
        {
            await DeviceApi.DeleteDeviceAsync(device.Id);
            await LoadSessionsAsync();
        }
        catch (Exception ex)
        {
            _sessionsError = ex.Message;
        }
        finally
        {
            _sessionsBusy = false;
        }
    }

    private async Task SignOutOthersAsync()
    {
        if (_currentUserId is null)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["SignOutOthersTitle"],
            L["SignOutOthersConfirm"],
            yesText: L["SignOutOthers"],
            cancelText: S["Cancel"]);
        if (confirmed != true)
            return;

        _sessionsBusy = true;
        try
        {
            await UserService.RevokeUserSessionsAsync(_currentUserId.Value, _currentDeviceId);
            Snackbar.Add(L["SessionsSignedOut"], K7Severity.Success);
            await LoadSessionsAsync();
        }
        catch (Exception ex)
        {
            _sessionsError = ex.Message;
        }
        finally
        {
            _sessionsBusy = false;
        }
    }

    private async Task LoadLoginMethodsAsync()
    {
        try
        {
            _loginMethods = await UserService.GetLoginMethodsAsync();
            _hasPassword = _loginMethods.HasPassword;
            _canRemovePassword = _loginMethods.CanRemovePassword;
            _localSignInEnabled = _loginMethods.LocalSignInEnabled;
            _twoFactorEnabled = _loginMethods.TwoFactorEnabled;
            _recoveryCodesLeft = _loginMethods.RecoveryCodesLeft;
            _canShowLinkOidc = _loginMethods.CanLinkOidc
                && DeviceService.GetClientType() == ClientType.Web;
        }
        catch
        {
            // Login methods may not be available for all users
        }
    }

    private async Task HandleOidcLinkResultAsync()
    {
        if (string.IsNullOrWhiteSpace(OidcLinkResult))
            return;

        switch (OidcLinkResult)
        {
            case "success":
                Snackbar.Add(L["OidcLinkSuccess"], K7Severity.Success);
                break;
            case "already_linked":
                Snackbar.Add(L["OidcLinkAlreadyLinked"], K7Severity.Info);
                break;
            case "conflict":
                await DialogService.ShowMessageBoxAsync(
                    L["OidcLinkConflictTitle"],
                    L["OidcLinkConflictMessage"],
                    yesText: S["Ok"]);
                break;
            case "disabled":
                Snackbar.Add(L["OidcLinkDisabled"], K7Severity.Warning);
                break;
            default:
                Snackbar.Add(L["OidcLinkError"], K7Severity.Error);
                break;
        }

        NavigationManager.NavigateTo(AuthenticationPath, replace: true);
    }

    private void LinkOidcAsync()
    {
        var returnUrl = Uri.EscapeDataString(AuthenticationPath);
        NavigationManager.NavigateTo(
            $"/api/authentication/link?returnUrl={returnUrl}",
            forceLoad: true);
    }

    private static string GetLetter(string? displayName, string? userName)
    {
        var name = displayName ?? userName;
        return string.IsNullOrEmpty(name) ? "?" : name[..1];
    }

    // Avatar
    private async Task UploadAvatar()
    {
        _avatarError = null;
        await JSRuntime.InvokeVoidAsync("K7.clickById", _avatarFileInputId);
    }

    private async Task OnFileSelected(InputFileChangeEventArgs e)
    {
        _avatarError = null;
        var file = e.File;

        if (file.Size > MaxAvatarSize)
        {
            _avatarError = L["AvatarTooLarge"];
            return;
        }

        try
        {
            using var memoryStream = new MemoryStream();
            await using (var browserStream = file.OpenReadStream(MaxAvatarSize))
            {
                await browserStream.CopyToAsync(memoryStream);
            }

            memoryStream.Position = 0;
            await UserService.UploadAvatarAsync(memoryStream, file.Name);
            var me = await UserService.GetCurrentUserAsync();
            _avatarUrl = me?.AvatarUrl;
            CacheLocalUserAvatar(_avatarUrl);
        }
        catch (Exception ex)
        {
            _avatarError = S["ErrorWithDetails", ex.Message];
        }
    }

    private async Task RemoveAvatar()
    {
        _avatarError = null;
        try
        {
            await UserService.RemoveAvatarAsync();
            _avatarUrl = null;
            CacheLocalUserAvatar(null);
        }
        catch (Exception ex)
        {
            _avatarError = S["ErrorWithDetails", ex.Message];
        }
    }

    // Profile
    private async Task SaveDisplayName()
    {
        _profileError = null;
        _profileSuccess = null;

        try
        {
            await UserService.UpdateProfileAsync(new UpdateProfileRequest { DisplayName = _displayName });
            _originalDisplayName = _displayName;
            _avatarLetter = GetLetter(_displayName, null);
            _profileSuccess = L["ProfileSaved"];
        }
        catch (Exception ex)
        {
            _profileError = S["ErrorWithDetails", ex.Message];
        }
    }

    // Email
    private async Task SaveEmail()
    {
        _emailError = null;
        _emailSuccess = null;

        if (string.IsNullOrWhiteSpace(_emailPassword))
        {
            _emailError = L["PasswordRequired"];
            return;
        }

        var email = string.IsNullOrWhiteSpace(_newEmail) ? "" : _newEmail.Trim();

        try
        {
            await UserService.UpdateEmailAsync(new UpdateEmailRequest { Email = email, CurrentPassword = _emailPassword! });
            _email = string.IsNullOrEmpty(email) ? null : email;
            _newEmail = _email ?? "";
            _emailPassword = null;
            _emailSuccess = L["EmailSaved"];
        }
        catch (Exception ex)
        {
            _emailError = S["ErrorWithDetails", ex.Message];
        }
    }

    // Password
    private async Task OpenPasswordDialog()
    {
        _passwordError = null;
        _passwordSuccess = null;

        var parameters = new K7DialogParameters<ChangePasswordDialog>
        {
            { x => x.HasPassword, _hasPassword },
            { x => x.CanRemovePassword, _canRemovePassword }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true };
        var dialog = await DialogService.ShowAsync<ChangePasswordDialog>(
            _hasPassword ? L["ChangePassword"] : L["SetPassword"], parameters, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled)
            return;

        if (result.Data is not PasswordDialogResult dialogResult)
            return;

        try
        {
            switch (dialogResult.Action)
            {
                case PasswordAction.Change:
                    await UserService.ChangePasswordAsync(new ChangePasswordRequest
                    {
                        CurrentPassword = dialogResult.CurrentPassword!,
                        NewPassword = dialogResult.NewPassword!
                    });
                    _passwordSuccess = L["PasswordChanged"];
                    break;

                case PasswordAction.Set:
                    await UserService.SetPasswordAsync(new SetPasswordRequest { NewPassword = dialogResult.NewPassword! });
                    _hasPassword = true;
                    _passwordSuccess = L["PasswordSet"];
                    break;

                case PasswordAction.Remove:
                    var passwordForRemoval = await ShowPasswordConfirmDialog();
                    if (passwordForRemoval is null) return;
                    await UserService.RemovePasswordAsync(new RemovePasswordRequest { CurrentPassword = passwordForRemoval });
                    _hasPassword = false;
                    _passwordSuccess = L["PasswordRemoved"];
                    break;
            }

            await LoadLoginMethodsAsync();
        }
        catch (Exception ex)
        {
            _passwordError = S["ErrorWithDetails", ex.Message];
        }
    }
    private async Task<string?> ShowPasswordConfirmDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true };
        var dialog = await DialogService.ShowAsync<PasswordConfirmDialog>(L["ConfirmPassword"], null, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled)
            return null;

        return result.Data as string;
    }

    // PIN
    private async Task SetPin()
    {
        ClearPinMessages();
        var pin = await ShowPinDialog(L["SetPinDialogTitle"]);
        if (pin is null) return;

        var confirm = await ShowPinDialog(L["ConfirmPinDialogTitle"]);
        if (confirm is null) return;

        if (pin != confirm)
        {
            _pinError = L["PinMismatch"];
            return;
        }

        await SavePin(pin);
    }

    private async Task ChangePin()
    {
        ClearPinMessages();
        var newPin = await ShowPinDialog(L["NewPinDialogTitle"]);
        if (newPin is null) return;

        var confirm = await ShowPinDialog(L["ConfirmNewPinDialogTitle"]);
        if (confirm is null) return;

        if (newPin != confirm)
        {
            _pinError = L["PinMismatch"];
            return;
        }

        await SavePin(newPin);
    }

    private async Task RemovePin()
    {
        ClearPinMessages();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RemovePinDialogTitle"],
            L["RemovePinConfirm"],
            yesText: S["Confirm"], cancelText: S["Cancel"]);

        if (confirmed != true) return;

        await SavePin(null);
    }

    private async Task SavePin(string? pin)
    {
        if (_currentUserId is null)
        {
            _pinError = L["UserUnknown"];
            return;
        }

        try
        {
            await UserService.UpdateUserPinAsync(_currentUserId.Value, pin);

            if (_identityUserId is not null)
                LocalUserService.SetPin(_identityUserId, pin);

            _hasPin = pin is not null;
            _pinSuccess = pin is not null ? L["PinSetSuccess"] : L["PinRemovedSuccess"];
        }
        catch (Exception ex)
        {
            _pinError = S["ErrorWithDetails", ex.Message];
        }
    }

    private async Task<string?> ShowPinDialog(string title)
    {
        var deviceType = await DeviceService.GetDeviceTypeAsync();
        var options = K7DialogServiceExtensions.CreatePinDialogOptions(deviceType);
        var dialog = await DialogService.ShowAsync<PinDialog>(title, null, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled)
            return null;

        return result.Data as string;
    }

    private void ClearPinMessages()
    {
        _pinError = null;
        _pinSuccess = null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_twoFactorSetup is not null && _qrRenderedUri != _twoFactorSetup.AuthenticatorUri)
        {
            _qrRenderedUri = _twoFactorSetup.AuthenticatorUri;
            await JSRuntime.InvokeVoidAsync("k7QrCode.generate", "two-factor-qr", _twoFactorSetup.AuthenticatorUri, 200);
        }
    }

    private async Task BeginTwoFactorSetupAsync()
    {
        ClearTwoFactorMessages();
        _recoveryCodes = [];
        try
        {
            _twoFactorSetup = await UserService.BeginTwoFactorSetupAsync();
            _qrRenderedUri = null;
        }
        catch (Exception ex)
        {
            _twoFactorError = S["ErrorWithDetails", ex.Message];
        }
    }

    private void CancelTwoFactorSetup()
    {
        _twoFactorSetup = null;
        _verifyCode = null;
        _qrRenderedUri = null;
        ClearTwoFactorMessages();
    }

    private async Task VerifyTwoFactorSetupAsync()
    {
        ClearTwoFactorMessages();
        if (string.IsNullOrWhiteSpace(_verifyCode))
        {
            _twoFactorError = L["VerificationCodeRequired"];
            return;
        }

        try
        {
            var result = await UserService.VerifyTwoFactorSetupAsync(new VerifyTwoFactorRequest { Code = _verifyCode });
            _twoFactorSetup = null;
            _verifyCode = null;
            _qrRenderedUri = null;
            _recoveryCodes = result.RecoveryCodes.ToList();
            _twoFactorEnabled = true;
            _twoFactorSuccess = L["TwoFactorEnabledSuccess"];
            await LoadLoginMethodsAsync();
        }
        catch (Exception ex)
        {
            _twoFactorError = S["ErrorWithDetails", ex.Message];
        }
    }

    private async Task GenerateRecoveryCodesAsync()
    {
        ClearTwoFactorMessages();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RegenerateRecoveryCodesTitle"],
            L["RegenerateRecoveryCodesConfirm"],
            yesText: S["Confirm"], cancelText: S["Cancel"]);

        if (confirmed != true) return;

        try
        {
            var result = await UserService.GenerateTwoFactorRecoveryCodesAsync();
            _recoveryCodes = result.RecoveryCodes.ToList();
            _twoFactorSuccess = L["RecoveryCodesGenerated"];
            await LoadLoginMethodsAsync();
        }
        catch (Exception ex)
        {
            _twoFactorError = S["ErrorWithDetails", ex.Message];
        }
    }

    private async Task DisableTwoFactorAsync()
    {
        ClearTwoFactorMessages();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DisableTwoFactorTitle"],
            L["DisableTwoFactorConfirm"],
            yesText: S["Confirm"], cancelText: S["Cancel"]);

        if (confirmed != true) return;

        try
        {
            await UserService.DisableTwoFactorAsync();
            _twoFactorEnabled = false;
            _recoveryCodesLeft = 0;
            _recoveryCodes = [];
            _twoFactorSuccess = L["TwoFactorDisabledSuccess"];
            await LoadLoginMethodsAsync();
        }
        catch (Exception ex)
        {
            _twoFactorError = S["ErrorWithDetails", ex.Message];
        }
    }

    private void ClearTwoFactorMessages()
    {
        _twoFactorError = null;
        _twoFactorSuccess = null;
    }

    // Login Methods
    private async Task UnlinkLogin(string provider)
    {
        _loginMethodsError = null;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["UnlinkLoginTitle"],
            L["UnlinkLoginConfirm"],
            yesText: S["Confirm"], cancelText: S["Cancel"]);

        if (confirmed != true) return;

        try
        {
            await UserService.UnlinkExternalLoginAsync(provider);
            await LoadLoginMethodsAsync();
        }
        catch (Exception ex)
        {
            _loginMethodsError = S["ErrorWithDetails", ex.Message];
        }
    }

    // Delete Account
    private async Task DeleteAccount()
    {
        _deleteError = null;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteAccountTitle"],
            L["DeleteAccountConfirm"],
            yesText: S["Confirm"], danger: true, cancelText: S["Cancel"]);

        if (confirmed != true) return;

        string? password = null;
        if (_hasPassword)
        {
            password = await ShowPasswordConfirmDialog();
            if (password is null) return;
        }

        try
        {
            await UserService.DeleteAccountAsync(new DeleteAccountRequest { CurrentPassword = password });
            NavigationManager.NavigateTo("/", forceLoad: true);
        }
        catch (Exception ex)
        {
            _deleteError = S["ErrorWithDetails", ex.Message];
        }
    }

    private void CacheLocalUserAvatar(string? avatarUrl)
    {
        if (string.IsNullOrEmpty(_identityUserId))
            return;

        var local = LocalUserService.GetAll()
            .FirstOrDefault(u => u.IdentityUserId == _identityUserId);
        if (local is null)
            return;

        local.AvatarUrl = avatarUrl;
        local.AvatarDominantColor = null;
        LocalUserService.SaveOrUpdate(local);
    }
}
