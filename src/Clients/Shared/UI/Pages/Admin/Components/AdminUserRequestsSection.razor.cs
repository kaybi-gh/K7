using System.Globalization;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// The requests of one account in its admin sheet: how many it made, with a link to the queue
/// filtered on it, and its quotas and rights apart from the server. Nothing shows while
/// requests are off on the server, or when the server cannot say.
/// </summary>
public partial class AdminUserRequestsSection
{
    // Same bounds as the server.
    private const int MaxQuotaLimit = 1000;
    private const int MaxQuotaDays = 365;

    private AdminUserMediaRequestsDto? _data;
    private Guid? _loadedFor;
    private int _loadVersion;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Parameter, EditorRequired] public Guid UserId { get; set; }

    /// <summary>An administrator has no quota and every right: the section only links to the queue.</summary>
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

    /// <summary>What the queue filtered on the account lists: its requests and the problems it reported.</summary>
    private static IReadOnlyList<string> CountBadges(AdminUserMediaRequestsDto data) =>
        [(data.RequestCount + data.IssueCount).ToString(CultureInfo.CurrentCulture)];

    private void OpenQueue() => Navigation.NavigateTo(AdminMediaRequestsPanel.RequesterHref(UserId));

    private string QuotaLabel(string kind) => kind switch
    {
        MediaRequestQuotaKinds.Serie => L["QuotaSerie"],
        MediaRequestQuotaKinds.Album => L["QuotaAlbum"],
        MediaRequestQuotaKinds.Artist => L["QuotaArtist"],
        _ => L["QuotaMovie"]
    };

    /// <summary>What the server gives when the account has nothing of its own.</summary>
    private string ServerQuotaLabel(AdminUserMediaRequestsDto data, string kind) =>
        data.ServerQuotas.TryGetValue(kind, out var quota) && quota.Limit > 0
            ? string.Format(L["ServerQuota"], quota.Limit, quota.Days)
            : L["ServerQuotaUnlimited"];

    private string RightLabel(string right) => right switch
    {
        MediaRequestRights.MusicDiscography => L["RightMusicDiscography"],
        MediaRequestRights.MusicAlbum => L["RightMusicAlbum"],
        MediaRequestRights.MusicFollow => L["RightMusicFollow"],
        MediaRequestRights.SerieWhole => L["RightSerieWhole"],
        MediaRequestRights.SerieSeason => L["RightSerieSeason"],
        MediaRequestRights.SerieUpcoming => L["RightSerieUpcoming"],
        MediaRequestRights.SerieWatching => L["RightSerieWatching"],
        _ => right
    };

    private string RightsLabel(IReadOnlyCollection<string> rights) =>
        rights.Count == 0 ? L["RightsNone"] : string.Join(", ", rights.Select(RightLabel));

    private Task SetQuotaModeAsync(string kind, MediaRequestQuotaMode mode)
    {
        if (_data is null)
            return Task.CompletedTask;

        // A quota of its own starts from the one of the server, so the fields hold real values.
        var quota = mode == MediaRequestQuotaMode.Custom
            ? _data.ServerQuotas.TryGetValue(kind, out var server) && server.Limit > 0
                ? new MediaRequestQuotaOverrideDto { Mode = mode, Limit = server.Limit, Days = server.Days }
                : new MediaRequestQuotaOverrideDto { Mode = mode }
            : new MediaRequestQuotaOverrideDto { Mode = mode };
        return SetQuotaAsync(kind, quota);
    }

    private Task SetQuotaAsync(string kind, MediaRequestQuotaOverrideDto quota)
    {
        if (_data is null)
            return Task.CompletedTask;

        var quotas = new Dictionary<string, MediaRequestQuotaOverrideDto>(_data.Policy.Quotas) { [kind] = quota };
        return SaveAsync(_data.Policy with { Quotas = quotas });
    }

    private Task SetMusicRightsModeAsync(bool custom)
    {
        if (_data is null)
            return Task.CompletedTask;

        // Rights of its own start from those of the server.
        return SaveAsync(_data.Policy with { MusicRights = custom ? [.. _data.DefaultRights.Music] : null });
    }

    private Task SetMusicRightsAsync(IReadOnlyList<string> rights) =>
        _data is null
            ? Task.CompletedTask
            : SaveAsync(_data.Policy with { MusicRights = MediaRequestRights.Normalize(rights, MediaRequestRights.Music) });

    private Task SetSerieRightsModeAsync(bool custom)
    {
        if (_data is null)
            return Task.CompletedTask;

        return SaveAsync(_data.Policy with { SerieRights = custom ? [.. _data.DefaultRights.Series] : null });
    }

    private Task SetSerieRightsAsync(IReadOnlyList<string> rights) =>
        _data is null
            ? Task.CompletedTask
            : SaveAsync(_data.Policy with { SerieRights = MediaRequestRights.Normalize(rights, MediaRequestRights.Series) });

    private async Task SaveAsync(UserMediaRequestPolicyDto policy)
    {
        if (_data is null || _saving)
            return;

        _saving = true;
        var previous = _data;
        _data = _data with { Policy = policy };
        try
        {
            await Discovery.UpdateUserMediaRequestPolicyAsync(UserId, policy);
            Snackbar.Add(L["Saved"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            _data = previous;
            Snackbar.Add(string.Format(L["SaveFailed"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
