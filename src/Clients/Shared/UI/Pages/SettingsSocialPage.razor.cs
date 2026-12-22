using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Federation.Social;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsSocialPage : IDisposable
{
    internal sealed record SocialFormState(
        FederationPrivacySettingsDto Privacy,
        ReviewPreferencesDto ReviewPreferences);

    private static readonly FederationContentType[] ContentTypes =
    [
        FederationContentType.Reviews,
        FederationContentType.Collections,
        FederationContentType.Playlists,
        FederationContentType.DynamicPlaylists,
        FederationContentType.PlaybackHistory,
        FederationContentType.TasteProfile,
        FederationContentType.Retrospective
    ];

    private bool _loading = true;
    private bool _detailsOpen;
    private bool _federationEnabled;

    // Lines set one by one, kept for the visit so that trying a profile can be undone.
    private FederationContentVisibilityDto? _customShare;
    private FederationContentVisibilityDto? _customView;
    private FederationPrivacySettingsDto _privacy = new();
    private ReviewPreferencesDto _reviewPreferences = new();
    private List<FederationVisibilityGrantDto> _shareGrants = [];
    private List<FederationVisibilityGrantDto> _viewGrants = [];
    private readonly SettingsFormTracker<SocialFormState> _formTracker = new();
    private readonly SettingsAutoSaveSession<SocialFormState> _autoSave;

    public SettingsSocialPage()
    {
        _autoSave = new SettingsAutoSaveSession<SocialFormState>(
            _formTracker,
            () => _loading ? null : GetFormState(),
            PersistAsync,
            work => InvokeAsync(work),
            StateHasChanged,
            ReportError);
    }

    public void Dispose() => _autoSave.Dispose();

    protected override void OnAfterRender(bool firstRender) => _autoSave.OnAfterRender();

    protected override async Task OnInitializedAsync()
    {
        _privacy = await ReviewService.GetFederationPrivacyAsync();
        _reviewPreferences = await ReviewService.GetReviewPreferencesAsync();
        _shareGrants = _privacy.Share.Grants.ToList();
        _viewGrants = _privacy.View.Grants.ToList();
        _privacy.Share.Grants = _shareGrants;
        _privacy.View.Grants = _viewGrants;
        _detailsOpen = GetProfile(share: true) is null || GetProfile(share: false) is null;
        _federationEnabled = await IsFederationEnabledAsync();
        CaptureFormState();
        _loading = false;
    }

    private SocialFormState GetFormState()
    {
        var privacy = _privacy with
        {
            Share = _privacy.Share with { Grants = _shareGrants.ToList() },
            View = _privacy.View with { Grants = _viewGrants.ToList() }
        };
        return new SocialFormState(privacy, _reviewPreferences);
    }

    private void CaptureFormState() => _formTracker.Capture(GetFormState());

    private void OnFormChanged() => StateHasChanged();

    private string GetContentLabel(FederationContentType contentType) => contentType switch
    {
        FederationContentType.Reviews => L["Reviews"],
        FederationContentType.Collections => L["Collections"],
        FederationContentType.Playlists => L["Playlists"],
        FederationContentType.DynamicPlaylists => L["DynamicPlaylists"],
        FederationContentType.TasteProfile => L["TasteProfile"],
        FederationContentType.Retrospective => L["Retrospective"],
        _ => L["PlaybackHistory"]
    };

    private async Task<bool> IsFederationEnabledAsync()
    {
        try
        {
            return (await ServerPreferences.GetServerFeatureFlagsAsync())?.FederationEnabled ?? false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Without an answer, do not claim that no server is linked.
            return true;
        }
    }

    /// <summary>The scope every kind of content has, or null when they differ or name people.</summary>
    private VisibilityScope? GetProfile(bool share)
    {
        var scope = GetScope(ContentTypes[0], share);
        return scope is not VisibilityScope.SpecificPeople && ContentTypes.All(type => GetScope(type, share) == scope)
            ? scope
            : null;
    }

    private List<ButtonGroupOption<VisibilityScope?>> GetProfileOptions(bool share)
    {
        var profile = GetProfile(share);
        var prefix = share ? "Share" : "View";
        var options = new List<ButtonGroupOption<VisibilityScope?>>
        {
            new(VisibilityScope.Nobody, L[prefix + "ProfileNobody"], Phosphor.Lock),
            new(VisibilityScope.LocalServer, L[prefix + "ProfileLocalServer"], Phosphor.Users),
            // Offered without federation too: it then waits for a server to be linked.
            new(VisibilityScope.Federation, L[prefix + "ProfileFederation"], Phosphor.Globe)
        };

        if (profile is null || (share ? _customShare : _customView) is not null)
            options.Add(new(null, L["ProfileCustom"], Phosphor.Sliders));

        return options;
    }

    private void ApplyProfile(VisibilityScope? profile, bool share)
    {
        if (profile is null)
        {
            if (share && _customShare is not null)
                _privacy.Share = _customShare with { };
            else if (!share && _customView is not null)
                _privacy.View = _customView with { };
        }
        else
        {
            if (GetProfile(share) is null)
            {
                if (share)
                    _customShare = _privacy.Share with { };
                else
                    _customView = _privacy.View with { };
            }

            foreach (var contentType in ContentTypes)
                SetShareScope(contentType, profile.Value, share);
        }

        OnFormChanged();
    }

    private VisibilityScope GetScope(FederationContentType contentType, bool share)
    {
        var side = share ? _privacy.Share : _privacy.View;
        return contentType switch
        {
            FederationContentType.Reviews => side.Reviews,
            FederationContentType.Collections => side.Collections,
            FederationContentType.Playlists => side.Playlists,
            FederationContentType.DynamicPlaylists => side.DynamicPlaylists,
            FederationContentType.TasteProfile => side.TasteProfile,
            FederationContentType.Retrospective => side.Retrospective,
            _ => side.PlaybackHistory
        };
    }

    private void SetShareScope(FederationContentType contentType, VisibilityScope scope, bool share)
    {
        if (share)
        {
            switch (contentType)
            {
                case FederationContentType.Reviews: _privacy.Share.Reviews = scope; break;
                case FederationContentType.Collections: _privacy.Share.Collections = scope; break;
                case FederationContentType.Playlists: _privacy.Share.Playlists = scope; break;
                case FederationContentType.DynamicPlaylists: _privacy.Share.DynamicPlaylists = scope; break;
                case FederationContentType.PlaybackHistory: _privacy.Share.PlaybackHistory = scope; break;
                case FederationContentType.TasteProfile: _privacy.Share.TasteProfile = scope; break;
                case FederationContentType.Retrospective: _privacy.Share.Retrospective = scope; break;
            }
        }
        else
        {
            switch (contentType)
            {
                case FederationContentType.Reviews: _privacy.View.Reviews = scope; break;
                case FederationContentType.Collections: _privacy.View.Collections = scope; break;
                case FederationContentType.Playlists: _privacy.View.Playlists = scope; break;
                case FederationContentType.DynamicPlaylists: _privacy.View.DynamicPlaylists = scope; break;
                case FederationContentType.PlaybackHistory: _privacy.View.PlaybackHistory = scope; break;
                case FederationContentType.TasteProfile: _privacy.View.TasteProfile = scope; break;
                case FederationContentType.Retrospective: _privacy.View.Retrospective = scope; break;
            }
        }

        OnFormChanged();
    }

    private void OnShareGrantsChanged(List<FederationVisibilityGrantDto> grants)
    {
        _shareGrants = grants;
        OnFormChanged();
    }

    private void OnViewGrantsChanged(List<FederationVisibilityGrantDto> grants)
    {
        _viewGrants = grants;
        OnFormChanged();
    }

    private async Task PersistAsync()
    {
        _privacy.Share.Grants = _shareGrants;
        _privacy.View.Grants = _viewGrants;
        await ReviewService.UpdateFederationPrivacyAsync(_privacy);
        await ReviewService.UpdateReviewPreferencesAsync(_reviewPreferences);
    }

    private void ReportError(Exception ex) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
}
