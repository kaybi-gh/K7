using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Layout;

public partial class AppNav : IDisposable
{
    private bool _profileMenuOpen;
    private bool _profileOverlayLockActive;
    private ElementReference _profilePopoverRef;
    private ElementReference _profileButtonRef;
    private DotNetObjectReference<LayerCloseCallback>? _profileCloseRef;
    private string _activeNav = "/";
    private bool _connected;
    private string _badgeClass = "offline";
    private string _badgeTitle = string.Empty;
    private string? _avatarUrl;
    private string? _avatarColor;
    private Guid? _userId;
    private string _avatarInitial = "?";
    private string? _viewingGroupLabel;
    private string? _sharedAvatarUrl;
    private string? _sharedAvatarColor;
    private string _sharedAvatarLetter = "?";
    private IReadOnlyList<K7AvatarGroupItem>? _sharedAvatarMembers;
    private bool _chatOpen;
    private readonly Dictionary<Guid, string> _knownParticipants = [];
    private int _adminStreamCount;
    private int _renderedNowPlayingCount = -1;
    private bool _joinedAdminStreams;
    private int _savedSessionCount;
    private bool _savedSessionsKnown;

    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;
    [Inject] private ICustomAuthenticationStateProvider CustomAuthenticationStateProvider { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthenticationStateProvider { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IStringLocalizer<AppNav> L { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;
    [Inject] private ILocalUserService LocalUsers { get; set; } = default!;
    [Inject] private ISyncPlayService SyncPlay { get; set; } = default!;
    [Inject] private ISharedProfileSessionService? SharedProfileSession { get; set; }
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NowPlayingService NowPlaying { get; set; } = default!;
    [Inject] private IMusicSessionApi MusicSessions { get; set; } = default!;
    [Inject] private MyRequestsNewsService News { get; set; } = default!;
    [Inject] private IAppExitService AppExit { get; set; } = default!;
    [Inject] private IAudioPlayerService AudioPlayer { get; set; } = default!;

    private int NowPlayingCount => NowPlaying.OtherDeviceSessions.Count;

    /// <summary>
    /// The one number on the avatar: what waits for the account. The requests with news and,
    /// for an administrator, what waits for a decision; each entry of the menu shows its own
    /// part. The sessions playing on other devices are a state, not something to act on: their
    /// number stays on the entry of the menu.
    /// </summary>
    private int AvatarBadgeCount => News.Count + News.ToHandle;

    private bool ShowSessionsLink =>
        NowPlayingCount > 0 || _savedSessionCount > 0 || !_savedSessionsKnown;

    public bool IsAnyMenuOpen => _profileMenuOpen;

    private bool IsNativeApp => DeviceService.GetClientType() != ClientType.Web;

    private string ProfileHref => _userId is { } id ? $"/users/{id}" : "/settings/account";

    /// <summary>
    /// Color behind the avatar in the menu: the one of the picture, or of the letter. A shared
    /// profile without its own picture goes from its first member shown to the second.
    /// </summary>
    private string AccountTintStyle
    {
        get
        {
            if (!string.IsNullOrEmpty(_sharedAvatarUrl))
                return DominantColorCss.ToVariableStyle("--account-tint", _sharedAvatarColor);

            if (_sharedAvatarMembers is { Count: > 0 } members)
            {
                var first = AvatarColor(members[0].Image, members[0].DominantColor, members[0].UserId);
                var second = members.Count > 1
                    ? AvatarColor(members[1].Image, members[1].DominantColor, members[1].UserId)
                    : null;
                return DominantColorCss.ToVariableStyle("--account-tint", first)
                    + DominantColorCss.ToVariableStyle("--account-tint-end", second);
            }

            return DominantColorCss.ToVariableStyle("--account-tint", AvatarColor(_avatarUrl, _avatarColor, _userId));
        }
    }

    // A picture whose color is not known yet keeps the default of the style sheet: the color of
    // the letter would have nothing to do with it.
    private static string? AvatarColor(string? image, string? dominantColor, Guid? userId) =>
        !string.IsNullOrEmpty(image) ? dominantColor
        : userId is { } id ? K7Avatar.GetColorForUser(id)
        : null;

    protected override async Task OnInitializedAsync()
    {
        ThemeService.ThemeOnChange += OnAppearanceChanged;
        NavigationManager.LocationChanged += OnLocationChanged;
        AuthenticationStateProvider.AuthenticationStateChanged += OnAuthStateChanged;
        HubClient.ConnectionStateChanged += OnConnectionStateChanged;
        NowPlaying.Changed += OnNowPlayingChanged;
        HubClient.MusicSessionsChanged += OnMusicSessionsChanged;
        SyncPlay.GroupUpdated += OnSyncPlayGroupUpdated;
        SyncPlay.ChatMessageReceived += OnChatMessageReceived;
        SyncPlay.ErrorReceived += OnSyncPlayErrorReceived;
        SharedProfileSession?.ActiveGroupChanged += OnSharedProfileChanged;
        News.Changed += OnNewsChanged;
        UpdateBadge(HubClient.State);
        UpdateSharedProfileState();
        UpdateActiveNav();
        await AuthenticationStateProvider.GetAuthenticationStateAsync();
        await LoadAvatarAsync();
        await NowPlaying.RefreshAsync();
        await RefreshSavedSessionsAsync();
        await BindAdminStreamCountAsync();
        await RefreshNewsAsync();
    }

    private async Task LoadAvatarAsync()
    {
        await ApplyLocalProfileAsync();
        try
        {
            var me = await UserService.GetCurrentUserAsync();
            if (me is not null)
            {
                _userId = me.Id;
                _avatarUrl = me.AvatarUrl;
                _avatarColor = me.AvatarDominantColor;
                var name = SystemUserLabel.ForName(me.DisplayName ?? me.UserName, S);
                _avatarInitial = string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant();
            }
            else
            {
                _userId = null;
                _avatarUrl = null;
                _avatarColor = null;
                _avatarInitial = "?";
            }
        }
        catch
        {
            // Avatar not critical
        }
    }

    /// <summary>
    /// Profile kept on this device (name, avatar) shown before the server answers. With the server
    /// out of reach a "?" read as a lost session; the connection badge already says offline.
    /// </summary>
    private async Task ApplyLocalProfileAsync()
    {
        try
        {
            var state = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            var identityUserId = AuthIdentity.GetUserId(state.User);
            if (identityUserId is null)
                return;

            var local = LocalUsers.GetAll()
                .FirstOrDefault(u => string.Equals(u.IdentityUserId, identityUserId, StringComparison.Ordinal));
            if (local is null)
                return;

            _userId = local.UserId;
            _avatarUrl = local.AvatarUrl;
            _avatarColor = local.AvatarDominantColor;
            var name = SystemUserLabel.ForName(local.DisplayName ?? local.UserName, S);
            _avatarInitial = string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant();
        }
        catch
        {
            // Avatar not critical
        }
    }

    private bool HandleBackButton()
    {
        if (!IsAnyMenuOpen)
            return false;

        _ = CloseAllAsync();
        InvokeAsync(StateHasChanged);
        return true;
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        _ = CloseAllAsync();
        UpdateActiveNav();
        InvokeAsync(StateHasChanged);
    }

    private void UpdateActiveNav()
    {
        var path = new Uri(NavigationManager.Uri).AbsolutePath;
        if (path == "/")
            _activeNav = "/";
        else if (path.StartsWith("/explore", StringComparison.OrdinalIgnoreCase)
                 || IsDiscoverPath(path))
            _activeNav = "/explore"; // Discover is a card of Explore.
        else if (path.StartsWith("/my-space", StringComparison.OrdinalIgnoreCase))
            _activeNav = "/my-space";
        else if (path.StartsWith("/search", StringComparison.OrdinalIgnoreCase))
            _activeNav = "/search";
        else
            _activeNav = "";
    }

    private static bool IsDiscoverPath(string path) =>
        path.Equals("/discover", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/discover/", StringComparison.OrdinalIgnoreCase);

    private void Navigate(string url)
    {
        NavigationManager.NavigateTo(url);
    }

    public async Task ToggleProfile()
    {
        var wasOpen = _profileMenuOpen;
        _profileMenuOpen = !_profileMenuOpen;

        if (_profileMenuOpen)
        {
            _ = RefreshSavedSessionsAsync();
            _ = RefreshNewsAsync();
            StateHasChanged();
            await UpdateProfileOverlayLockAsync();
            await Task.Yield();
            _profileCloseRef?.Dispose();
            _profileCloseRef = DotNetObjectReference.Create(new LayerCloseCallback(() =>
            {
                _profileMenuOpen = false;
                _ = ReleaseProfileOverlayLockAsync();
                InvokeAsync(StateHasChanged);
            }));
            try
            {
                await SpatialNav.PushLayerAsync(_profilePopoverRef, "popover", new SpatialNavLayerOptions
                {
                    OnClose = _profileCloseRef
                });
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
        }
        else if (wasOpen)
        {
            await ReleaseProfileOverlayLockAsync();
            try { await SpatialNav.PopLayerAsync(_profilePopoverRef); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
            StateHasChanged();
            await Task.Yield();
            try { await _profileButtonRef.FocusAsync(); }
            catch { }
        }
    }

    public async Task CloseAllAsync()
    {
        if (_profileMenuOpen)
        {
            _profileMenuOpen = false;
            await ReleaseProfileOverlayLockAsync();
            try { await SpatialNav.PopLayerAsync(_profilePopoverRef); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
        }
    }

    public void CloseAll()
    {
        _profileMenuOpen = false;
        _ = ReleaseProfileOverlayLockAsync();
    }

    private async Task UpdateProfileOverlayLockAsync()
    {
        if (!_profileMenuOpen || _profileOverlayLockActive)
            return;

        try
        {
            _profileOverlayLockActive = await JS.InvokeAsync<bool>("K7.acquireMobileBackgroundInteractionLock");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
        {
        }
    }

    private async Task ReleaseProfileOverlayLockAsync()
    {
        if (!_profileOverlayLockActive)
            return;

        try
        {
            await JS.InvokeVoidAsync("K7.releaseMobileBackgroundInteractionLock");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
        {
        }

        _profileOverlayLockActive = false;
    }

    private void OnConnectionStateChanged(HubConnectionState state)
    {
        UpdateBadge(state);
        InvokeAsync(StateHasChanged);

        // Back online: the avatar may still be the local copy, or nothing if the first load failed.
        if (state == HubConnectionState.Connected)
            ReloadAvatarAsync().FireAndForget();
    }

    private async Task ReloadAvatarAsync()
    {
        await LoadAvatarAsync();
        await InvokeAsync(StateHasChanged);
    }

    private void UpdateBadge(HubConnectionState state)
    {
        _connected = state == HubConnectionState.Connected;
        (_badgeClass, _badgeTitle) = state switch
        {
            HubConnectionState.Connected => ("connected", L["Connected"]),
            _ => ("offline", L["Reconnecting"])
        };
    }

    // The slot of the mini player depends on an appearance setting.
    private void OnAppearanceChanged() => InvokeAsync(StateHasChanged).FireAndForget();

    private void SwitchUser()
    {
        CloseAll();
        NavigationManager.NavigateTo("/select-profile");
    }

    private async Task Login()
    {
        CloseAll();
        await CustomAuthenticationStateProvider.LoginAsync();
    }

    /// <summary>
    /// In the browser there is only signing out. An app asks first: people press this to close
    /// K7, and signing out takes their profile off the device.
    /// </summary>
    private async Task QuitAsync()
    {
        if (!IsNativeApp)
        {
            await Logout();
            return;
        }

        CloseAll();
        var dialog = await DialogService.ShowAsync<QuitDialog>(
            AppExit.CanExit ? L["Quit"] : L["Logout"],
            options: new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true });
        var result = await dialog.Result;
        if (result is null || result.Canceled || result.Data is not QuitChoice choice)
            return;

        if (choice == QuitChoice.SignOut)
        {
            await Logout();
            return;
        }

        AudioPlayer.Stop();
        AppExit.Exit();
    }

    private async Task Logout()
    {
        CloseAll();
        await CustomAuthenticationStateProvider.LogoutAsync();
        NavigationManager.NavigateTo("/");
    }

    private void OnAuthStateChanged(Task<AuthenticationState> task) => OnAuthStateChangedAsync(task).FireAndForget();

    private async Task OnAuthStateChangedAsync(Task<AuthenticationState> task)
    {
        try
        {
            var state = await task;
            await LoadAvatarAsync();
            await BindAdminStreamCountAsync();
            if (state.User.Identity?.IsAuthenticated == true)
                await RefreshNewsAsync();
            else
                News.Reset();
        }
        catch { }
        await InvokeAsync(StateHasChanged);
    }

    // The nav only shows how many other devices play: their 10 s heartbeats change positions,
    // not the count, and used to re-render the whole nav every few seconds.
    private void OnNowPlayingChanged()
    {
        var count = NowPlayingCount;
        if (count == _renderedNowPlayingCount)
            return;

        _renderedNowPlayingCount = count;
        InvokeAsync(StateHasChanged);
    }

    private void OnMusicSessionsChanged() => _ = RefreshSavedSessionsAsync();

    private void OnNewsChanged() => InvokeAsync(StateHasChanged).FireAndForget();

    // Nobody signed in: the server would refuse, and there is nothing to tell.
    private async Task RefreshNewsAsync()
    {
        try
        {
            var auth = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            if (auth.User.Identity?.IsAuthenticated != true)
                return;

            await News.RefreshAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
        }
    }

    private async Task RefreshSavedSessionsAsync()
    {
        try
        {
            var all = await MusicSessions.GetMusicSessionsAsync();
            _savedSessionCount = all.Count;
            _savedSessionsKnown = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _savedSessionsKnown = false;
        }

        await InvokeAsync(StateHasChanged);
    }

    private void OnSharedProfileChanged() => InvokeAsync(async () =>
    {
        UpdateSharedProfileState();
        await RefreshSavedSessionsAsync();
        StateHasChanged();
    });

    private async Task BindAdminStreamCountAsync()
    {
        try
        {
            var auth = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            if (auth.User.IsInRole(Roles.Administrator))
            {
                if (!_joinedAdminStreams)
                {
                    HubClient.ActiveStreamsUpdated += OnAdminStreamsUpdated;
                    await HubClient.JoinAdminStreamsGroupAsync(this);
                    _joinedAdminStreams = true;
                }
            }
            else if (_joinedAdminStreams)
            {
                HubClient.ActiveStreamsUpdated -= OnAdminStreamsUpdated;
                await HubClient.LeaveAdminStreamsGroupAsync(this);
                _joinedAdminStreams = false;
                _adminStreamCount = 0;
            }
        }
        catch
        {
        }
    }

    private void OnAdminStreamsUpdated(IReadOnlyList<ActiveStreamDto> streams)
    {
        // Pushed every 2 s while streams run; only the count is displayed.
        if (streams.Count == _adminStreamCount)
            return;

        _adminStreamCount = streams.Count;
        InvokeAsync(StateHasChanged);
    }

    public void Dispose()
    {
        ThemeService.ThemeOnChange -= OnAppearanceChanged;
        NavigationManager.LocationChanged -= OnLocationChanged;
        AuthenticationStateProvider.AuthenticationStateChanged -= OnAuthStateChanged;
        HubClient.ConnectionStateChanged -= OnConnectionStateChanged;
        NowPlaying.Changed -= OnNowPlayingChanged;
        HubClient.MusicSessionsChanged -= OnMusicSessionsChanged;
        News.Changed -= OnNewsChanged;
        if (_joinedAdminStreams)
            HubClient.ActiveStreamsUpdated -= OnAdminStreamsUpdated;
        SyncPlay.GroupUpdated -= OnSyncPlayGroupUpdated;
        SyncPlay.ChatMessageReceived -= OnChatMessageReceived;
        SyncPlay.ErrorReceived -= OnSyncPlayErrorReceived;
        if (SharedProfileSession is not null)
            SharedProfileSession.ActiveGroupChanged -= OnSharedProfileChanged;
        if (_profileMenuOpen)
        {
            _ = ReleaseProfileOverlayLockAsync();
            try { _ = SpatialNav.PopLayerAsync(_profilePopoverRef); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException) { }
        }
        _profileCloseRef?.Dispose();
    }

    private void OnSyncPlayGroupUpdated()
    {
        var participants = SyncPlay.CurrentGroup?.Participants;
        if (participants is not null)
        {
            var isFirstUpdate = _knownParticipants.Count == 0;
            var myUserId = HubClient.ConnectedUserId;
            var currentIds = participants.Select(p => p.DeviceId).ToHashSet();

            if (!isFirstUpdate)
            {
                foreach (var (deviceId, displayName) in _knownParticipants)
                {
                    if (!currentIds.Contains(deviceId))
                    {
                        Snackbar.Add(string.Format(L["SyncPlayParticipantLeft"], SystemUserLabel.ForName(displayName, S)), K7Severity.Info);
                    }
                }

                foreach (var p in participants)
                {
                    if (!_knownParticipants.ContainsKey(p.DeviceId) && p.UserId != myUserId)
                    {
                        Snackbar.Add(string.Format(L["SyncPlayParticipantJoined"], SystemUserLabel.ForName(p.DisplayName, S)), K7Severity.Info);
                    }
                }
            }

            _knownParticipants.Clear();
            foreach (var p in participants)
            {
                _knownParticipants[p.DeviceId] = p.DisplayName;
            }
        }
        else
        {
            _knownParticipants.Clear();
        }

        InvokeAsync(StateHasChanged);
    }

    private void OnSyncPlayErrorReceived(string errorCode)
    {
        if (errorCode == "kicked")
        {
            _knownParticipants.Clear();
            Snackbar.Add(L["SyncPlayKicked"], K7Severity.Warning);
        }
    }

    private void OnChatMessageReceived(SyncPlayChatMessageDto message)
    {
        if (_chatOpen || string.IsNullOrEmpty(message.DisplayName) || SyncPlay.IsOwnMessage(message.MessageId))
            return;

        Snackbar.Add($"{SystemUserLabel.ForName(message.DisplayName, S)}: {message.Text}", K7Severity.Info);
    }

    private async Task OpenSyncPlayDialog()
    {
        CloseAll();
        _chatOpen = true;
        await DialogService.ShowAsync<SyncPlayDialog>(L["SyncPlay"], options: new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true });
        _chatOpen = false;
    }

    private void UpdateSharedProfileState()
    {
        var activeGroup = SharedProfileSession?.ActiveGroup;
        _sharedAvatarUrl = activeGroup?.AvatarUrl;
        _sharedAvatarColor = activeGroup?.AvatarDominantColor;
        _sharedAvatarLetter = string.IsNullOrEmpty(activeGroup?.Name)
            ? "?"
            : activeGroup.Name[..1].ToUpperInvariant();
        _sharedAvatarMembers = string.IsNullOrEmpty(_sharedAvatarUrl) && activeGroup is { Members.Count: > 0 }
            ? activeGroup.Members
                .Select(m => new K7AvatarGroupItem
                {
                    UserId = m.UserId,
                    Image = m.AvatarUrl,
                    DominantColor = m.AvatarDominantColor,
                    Letter = GetMemberInitial(m.DisplayName)
                })
                .ToList()
            : null;

        if (DeviceService.GetClientType() == K7.Server.Domain.Enums.ClientType.Web)
        {
            _viewingGroupLabel = null;
            return;
        }

        _viewingGroupLabel = activeGroup?.Name;
    }

    private static string GetMemberInitial(string? displayName) =>
        string.IsNullOrEmpty(displayName) ? "?" : displayName[..1].ToUpperInvariant();
}
