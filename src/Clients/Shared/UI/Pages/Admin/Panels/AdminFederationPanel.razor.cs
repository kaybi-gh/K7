using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Extensions;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminFederationPanel : IDisposable
{
    [Inject] private IFederationService FederationService { get; set; } = default!;
    [Inject] private IReviewService ReviewService { get; set; } = default!;
    [Inject] private IServerPreferencesService ServerPreferencesService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private ILogger<AdminFederationPanel> Logger { get; set; } = default!;

    private bool _isLoading = true;
    private bool _federationEnabled;
    private bool _invitationsEnabled;
    private Guid? _testingPeerId;
    private List<PeerServerDto>? _peers;
    private List<PeerRequestDto>? _requests;
    private List<PeerServerDto> _outboundPeers = [];
    private List<PeerServerDto> _inboundPeers = [];
    private FederationSocialPolicyDto _socialPolicy = new();
    private bool _savingPolicy;
    private readonly SettingsFormTracker<FederationSocialPolicyDto> _policyTracker = new();
    private volatile bool _disposed;

    private static readonly FederationContentType[] _socialContentTypes =
    [
        FederationContentType.Reviews,
        FederationContentType.Collections,
        FederationContentType.Playlists,
        FederationContentType.DynamicPlaylists,
        FederationContentType.PlaybackHistory,
        FederationContentType.TasteProfile,
        FederationContentType.Retrospective
    ];

    private bool IsPolicyDirty => _policyTracker.IsDirty(_socialPolicy);

    private void SubscribeHubEvents()
    {
        UnsubscribeHubEvents();
        HubClient.PeerStateChanged += OnPeerStateChanged;
        HubClient.PeerRequestReceived += OnPeerRequestReceived;
        HubClient.PeerTestResultReceived += OnPeerTestResultReceived;
    }

    private void UnsubscribeHubEvents()
    {
        HubClient.PeerStateChanged -= OnPeerStateChanged;
        HubClient.PeerRequestReceived -= OnPeerRequestReceived;
        HubClient.PeerTestResultReceived -= OnPeerTestResultReceived;
    }

    protected override async Task OnInitializedAsync()
    {
        var flags = await ServerPreferencesService.GetServerFeatureFlagsAsync();
        _federationEnabled = flags?.FederationEnabled ?? false;
        _invitationsEnabled = flags?.FederationInvitationsEnabled ?? true;

        if (_federationEnabled)
        {
            _socialPolicy = await ReviewService.GetFederationSocialPolicyAsync();
            EnsureSocialPolicyDefaults();
            await LoadData();
            await HubClient.JoinAdminFederationGroupAsync();
            SubscribeHubEvents();
        }
        else
        {
            _isLoading = false;
        }
    }

    private FederationContentTypePolicyDto GetContentPolicy(FederationContentType contentType)
    {
        if (!_socialPolicy.Policies.TryGetValue(contentType, out var policy))
        {
            policy = new FederationContentTypePolicyDto();
            _socialPolicy.Policies[contentType] = policy;
        }

        return policy;
    }

    private void ToggleOutbound(FederationContentType contentType)
    {
        var policy = GetContentPolicy(contentType);
        policy.Outbound = !policy.Outbound;
        StateHasChanged();
    }

    private void ToggleInbound(FederationContentType contentType)
    {
        var policy = GetContentPolicy(contentType);
        policy.Inbound = !policy.Inbound;
        StateHasChanged();
    }

    private string GetSocialContentLabel(FederationContentType contentType) => contentType switch
    {
        FederationContentType.Reviews => L["SocialContentReviews"],
        FederationContentType.Collections => L["SocialContentCollections"],
        FederationContentType.Playlists => L["SocialContentPlaylists"],
        FederationContentType.DynamicPlaylists => L["SocialContentDynamicPlaylists"],
        FederationContentType.PlaybackHistory => L["SocialContentPlaybackHistory"],
        FederationContentType.TasteProfile => L["SocialContentTasteProfile"],
        FederationContentType.Retrospective => L["SocialContentRetrospective"],
        _ => contentType.ToString()
    };

    private void EnsureSocialPolicyDefaults()
    {
        foreach (var contentType in _socialContentTypes)
        {
            if (!_socialPolicy.Policies.ContainsKey(contentType))
                _socialPolicy.Policies[contentType] = new FederationContentTypePolicyDto();
        }

        _policyTracker.Capture(_socialPolicy);
    }

    private void CancelPolicyChanges() => _socialPolicy = _policyTracker.Restore();

    private async Task SaveSocialPolicyAsync()
    {
        if (_savingPolicy || !IsPolicyDirty)
            return;

        _savingPolicy = true;
        var snapshot = _policyTracker.Snapshot(_socialPolicy);
        try
        {
            await ReviewService.UpdateFederationSocialPolicyAsync(_socialPolicy);
            _policyTracker.CaptureSnapshot(snapshot);
            Snackbar.Add(L["SocialPolicySaved"], K7Severity.Success);
        }
        catch
        {
            Snackbar.Add(L["SocialPolicySaveError"], K7Severity.Error);
        }
        finally
        {
            _savingPolicy = false;
        }
    }

    private async Task LoadData()
    {
        _isLoading = true;
        try
        {
            _peers = await FederationService.GetPeerServersAsync();
            _requests = await FederationService.GetPeerRequestsAsync();
        }
        catch
        {
            Snackbar.Add(L["LoadError"], K7Severity.Error);
        }
        finally
        {
            UpdatePeerLists();
            _isLoading = false;
        }
    }

    private async Task OnFederationEnabledChanged(bool enabled)
    {
        _federationEnabled = enabled;
        await UpdateFlagsAsync();

        if (_federationEnabled)
        {
            _socialPolicy = await ReviewService.GetFederationSocialPolicyAsync();
            EnsureSocialPolicyDefaults();
            await LoadData();
            try
            {
                await HubClient.JoinAdminFederationGroupAsync();
                SubscribeHubEvents();
            }
            catch
            {
            }
        }
        else
        {
            UnsubscribeHubEvents();
            HubClient.LeaveAdminFederationGroupAsync().FireAndForget(Logger);
            _peers = null;
            _requests = null;
            UpdatePeerLists();
            _isLoading = false;
        }
    }

    private async Task OnInvitationsEnabledChanged(bool enabled)
    {
        _invitationsEnabled = enabled;
        await UpdateFlagsAsync();
    }

    private async Task UpdateFlagsAsync()
    {
        try
        {
            var current = await ServerPreferencesService.GetServerFeatureFlagsAsync();
            await ServerPreferencesService.UpdateServerFeatureFlagsAsync(
                current with
                {
                    FederationEnabled = _federationEnabled,
                    FederationInvitationsEnabled = _invitationsEnabled
                });
        }
        catch
        {
            Snackbar.Add(L["LoadError"], K7Severity.Error);
            var flags = await ServerPreferencesService.GetServerFeatureFlagsAsync();
            _federationEnabled = flags.FederationEnabled;
            _invitationsEnabled = flags.FederationInvitationsEnabled;
        }
    }

    private async Task OpenRequestDialog()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var dialog = await DialogService.ShowAsync<RequestPeerDialog>(L["AddPeerTitle"], null, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled || result.Data is not string remoteUrl)
            return;

        try
        {
            await FederationService.RequestPeerAsync(remoteUrl);
            Snackbar.Add(L["RequestSent"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["RequestError"], K7Severity.Error);
        }
    }

    private async Task AcceptRequest(PeerRequestDto request)
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters<AcceptPeerRequestDialog>
        {
            { x => x.RequesterName, request.RequesterName },
            { x => x.RequesterUrl, request.RequesterUrl }
        };
        var dialog = await DialogService.ShowAsync<AcceptPeerRequestDialog>(L["AcceptTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled || result.Data is not AcceptPeerResult acceptResult)
            return;

        try
        {
            await FederationService.AcceptPeerAsync(request.Id, acceptResult.LibraryIds, acceptResult.AutoShareNewLibraries);
            Snackbar.Add(L["PeerAccepted"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["AcceptError"], K7Severity.Error);
        }
    }

    private async Task RejectRequest(PeerRequestDto request)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RejectTitle"],
            string.Format(L["RejectMessage"], request.RequesterName),
            yesText: L["RejectConfirm"],
            cancelText: L["Cancel"]);

        if (confirmed is not true)
            return;

        try
        {
            await FederationService.RejectPeerAsync(request.Id);
            Snackbar.Add(L["PeerRejected"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["RejectError"], K7Severity.Error);
        }
    }

    private async Task EditPeer(PeerServerDto peer)
    {
        var parameters = new K7DialogParameters { ["Peer"] = peer };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var dialog = await DialogService.ShowAsync<PeerSettingsDialog>(L["SettingsTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled || result.Data is not UpdatePeerRequest request)
            return;

        try
        {
            await FederationService.UpdatePeerAsync(peer.Id, request);
            Snackbar.Add(L["PeerUpdated"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["UpdateError"], K7Severity.Error);
        }
    }

    private async Task TestPeer(PeerServerDto peer)
    {
        _testingPeerId = peer.Id;
        try
        {
            var reachable = await FederationService.TestPeerAsync(peer.Id);
            Snackbar.Add(
                reachable ? L["TestSuccess"] : L["TestFailed"],
                reachable ? K7Severity.Success : K7Severity.Warning);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["TestFailed"], K7Severity.Error);
        }
        finally
        {
            _testingPeerId = null;
        }
    }

    private async Task SyncPeer(PeerServerDto peer)
    {
        try
        {
            await FederationService.SyncPeerAsync(peer.Id);
            Snackbar.Add(L["SyncStarted"], K7Severity.Success);
        }
        catch
        {
            Snackbar.Add(L["SyncError"], K7Severity.Error);
        }
    }

    private async Task DeletePeer(PeerServerDto peer)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteTitle"],
            string.Format(L["DeleteMessage"], peer.BaseUrl),
            yesText: L["DeleteConfirm"], danger: true,
            cancelText: L["Cancel"]);

        if (confirmed is not true)
            return;

        try
        {
            await FederationService.RevokePeerAsync(peer.Id);
            Snackbar.Add(L["PeerDeleted"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["DeleteError"], K7Severity.Error);
        }
    }

    private async Task RevokePeer(PeerServerDto peer)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RevokeTitle"],
            string.Format(L["RevokeMessage"], peer.BaseUrl),
            yesText: L["RevokeConfirm"], danger: true,
            cancelText: L["Cancel"]);

        if (confirmed is not true)
            return;

        try
        {
            await FederationService.RevokePeerAsync(peer.Id);
            Snackbar.Add(L["PeerRevoked"], K7Severity.Success);
            await LoadData();
        }
        catch
        {
            Snackbar.Add(L["RevokeError"], K7Severity.Error);
        }
    }

    private static string GetStatusColor(PeerStatus status) => status switch
    {
        PeerStatus.Active => "success",
        PeerStatus.Pending => "warning",
        PeerStatus.Revoked => "danger",
        PeerStatus.Rejected => "danger",
        _ => "default"
    };

    private string GetStatusLabel(PeerStatus status) => status switch
    {
        PeerStatus.Active => L["StatusActive"],
        PeerStatus.Pending => L["StatusPending"],
        PeerStatus.Revoked => L["StatusRevoked"],
        PeerStatus.Rejected => L["StatusRejected"],
        _ => L["StatusUnknown"]
    };

    private void OnPeerStateChanged(Guid peerId, int newStatus)
    {
        if (_disposed) return;

        InvokeAsync(async () =>
        {
            await LoadData();
            StateHasChanged();
        }).FireAndForget(Logger);
    }

    private void OnPeerRequestReceived(PeerRequestDto request)
    {
        if (_disposed) return;

        InvokeAsync(async () =>
        {
            await LoadData();
            StateHasChanged();
        }).FireAndForget(Logger);
    }

    private void OnPeerTestResultReceived(Guid peerId, bool reachable)
    {
        if (_disposed) return;

        InvokeAsync(async () =>
        {
            await LoadData();
            StateHasChanged();
        }).FireAndForget(Logger);
    }

    public void Dispose()
    {
        _disposed = true;
        UnsubscribeHubEvents();
        HubClient.LeaveAdminFederationGroupAsync().FireAndForget(Logger);
    }

    private void UpdatePeerLists()
    {
        _outboundPeers = _peers?.Where(peer => !peer.IsProvider).ToList() ?? [];
        _inboundPeers = _peers?.Where(peer => peer.IsProvider).ToList() ?? [];
    }
}
