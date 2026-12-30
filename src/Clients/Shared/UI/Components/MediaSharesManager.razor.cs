using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Shares;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Manages public share links: the list, and the sheet of the selected share with its
/// settings, actions and recent visitors. Used for a user's own shares and, for
/// administrators, for the shares of every user.
/// </summary>
public partial class MediaSharesManager
{
    [Inject] private IMediaShareService ShareService { get; set; } = default!;
    [Inject] private IMediaSharingAccess SharingAccess { get; set; } = default!;
    [Inject] private IK7ServerService ServerService { get; set; } = default!;
    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;

    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter, EditorRequired] public string Subtitle { get; set; } = "";

    /// <summary>Route of the list. The sheet of a share lives at "{BasePath}/{id}".</summary>
    [Parameter, EditorRequired] public string BasePath { get; set; } = "";

    /// <summary>Share whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? ShareId { get; set; }

    /// <summary>Administrators only: list the shares of every user instead of the current one.</summary>
    [Parameter] public bool ShowAllUsers { get; set; }

    /// <summary>Extra buttons of the page header.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    private static readonly MediaType[] _mediaTypes =
    [
        MediaType.Movie,
        MediaType.Serie,
        MediaType.SerieSeason,
        MediaType.SerieEpisode,
        MediaType.MusicArtist,
        MediaType.MusicAlbum,
        MediaType.MusicTrack
    ];

    private MediaSharingAvailabilityDto? _availability;
    private Dictionary<Guid, string> _userNames = [];
    private bool _isSavingEnabled;

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ShowAllUsers ? ListFilterKeys.AdminShares : ListFilterKeys.MyShares;
    protected override JsonTypeInfo<MediaSharesFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.MediaSharesFilterState;
    protected override MediaSharesFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => ShareId?.ToString("N");

    // The recent visitors only come with a share read on its own.
    protected override bool ListItemsArePartial => true;

    /// <summary>Editing needs the feature on and the capability. Revoking and deleting do not.</summary>
    private bool CanEdit => _availability is { CanCreate: true };

    protected override string KeyOf(MediaShareDto item) => item.Id.ToString("N");

    protected override PagedListLoader<MediaShareDto> CreateLoader(MediaSharesFilterState filters)
    {
        var request = new MediaSharesPageRequest
        {
            All = ShowAllUsers,
            CreatorId = ShowAllUsers ? filters.CreatorId : null,
            Status = filters.Status,
            MediaType = filters.MediaType,
            Search = filters.Search,
            Sort = filters.Sort
        };
        return new(
            async (number, size) => await ShareService.GetMediaSharesPageAsync(request, number, size),
            KeyOf,
            shares => Task.FromResult(MediaShareListFilter.Apply(shares, request)));
    }

    protected override Task<MediaShareDto?> ReadItemAsync(string key) => ShareService.GetMediaShareAsync(Guid.Parse(key));

    protected override IReadOnlyDictionary<string, string?> ToQuery(MediaSharesFilterState filters) => new Dictionary<string, string?>
    {
        ["userId"] = filters.CreatorId?.ToString(),
        ["status"] = filters.Status?.ToString(),
        ["type"] = filters.MediaType?.ToString(),
        ["sort"] = filters.Sort == default ? null : filters.Sort.ToString(),
        ["q"] = filters.Search
    };

    protected override MediaSharesFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseGuid(query.GetValueOrDefault("userId")),
        ParseEnum<MediaShareStatus>(query.GetValueOrDefault("status")),
        ParseEnum<MediaType>(query.GetValueOrDefault("type")),
        ParseEnum<MediaSharesOrderingOption>(query.GetValueOrDefault("sort")) ?? default,
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(MediaSharesFilterState filters) => filters.Search;

    protected override MediaSharesFilterState WithSearch(MediaSharesFilterState filters, string? search) =>
        filters with { Search = search };

    protected override MediaSharesFilterState ClearFilters(MediaSharesFilterState filters) => new(Sort: filters.Sort);

    protected override async Task LoadContextAsync()
    {
        _availability = await SharingAccess.GetAsync();
        if (ShowAllUsers)
            _userNames = await UserNames.LoadAsync(UserService, S);
    }

    /// <summary>
    /// Server switch for public shares, shown to administrators. Saved as soon as it is flipped.
    /// Turning it off closes every link at once without deleting any share.
    /// </summary>
    private async Task OnEnabledChangedAsync(bool enabled)
    {
        if (_isSavingEnabled || _availability is null || enabled == _availability.Enabled)
            return;

        _isSavingEnabled = true;
        try
        {
            var current = await ServerPreferences.GetServerFeatureFlagsAsync();
            await ServerPreferences.UpdateServerFeatureFlagsAsync(current with { PublicSharesEnabled = enabled });
            SharingAccess.Invalidate();
            _availability = await SharingAccess.GetAsync();
            await ReloadAsync();
        }
        catch (Exception)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
        finally
        {
            _isSavingEnabled = false;
        }
    }

    private async Task OpenEditDialog(MediaShareDto share)
    {
        var parameters = new K7DialogParameters
        {
            [nameof(ShareMediaDialog.ExistingShare)] = share
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };

        var dialog = await DialogService.ShowAsync<ShareMediaDialog>(share.MediaTitle, parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            await ReloadAsync();
            Snackbar.Add(L["ShareUpdated"], K7Severity.Success);
        }
    }

    private async Task ConfirmRegenerate(MediaShareDto share)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["NewLinkConfirmTitle"],
            L["NewLinkConfirmMessage"],
            yesText: L["ActionNewLink"],
            noText: S["Cancel"]);

        if (confirmed != true)
            return;

        try
        {
            var link = await ShareService.RegenerateMediaShareLinkAsync(share.Id);
            var parameters = new K7DialogParameters
            {
                [nameof(ShareLinkDialog.Link)] = ShareLinkBuilder.Build(ServerService, share.Id, link.Token)
            };
            var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
            var dialog = await DialogService.ShowAsync<ShareLinkDialog>(share.MediaTitle, parameters, options);
            await dialog.Result;
            await ReloadAsync();
        }
        catch (Exception)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
    }

    private async Task ConfirmRevoke(MediaShareDto share)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RevokeConfirmTitle"],
            string.Format(L["RevokeConfirmMessage"], share.MediaTitle),
            yesText: L["ActionRevoke"], danger: true,
            noText: S["Cancel"]);

        if (confirmed != true)
            return;

        try
        {
            await ShareService.RevokeMediaShareAsync(share.Id);
            await ReloadAsync();
            Snackbar.Add(L["ShareRevoked"], K7Severity.Success);
        }
        catch (Exception)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
    }

    private async Task ConfirmDelete(MediaShareDto share)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteConfirmTitle"],
            string.Format(L["DeleteConfirmMessage"], share.MediaTitle),
            yesText: S["Delete"], danger: true,
            noText: S["Cancel"]);

        if (confirmed != true)
            return;

        try
        {
            await ShareService.DeleteMediaShareAsync(share.Id);
            await ReloadAfterDeleteAsync([KeyOf(share)]);
            Snackbar.Add(L["ShareDeleted"], K7Severity.Success);
        }
        catch (Exception)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
    }

    private static string GetRowTitle(MediaShareDto share) =>
        string.IsNullOrWhiteSpace(share.Label) ? share.MediaTitle : share.Label;

    private string GetRowSubtitle(MediaShareDto share)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(share.Label))
            parts.Add(share.MediaTitle);
        else if (!string.IsNullOrWhiteSpace(share.MediaSubtitle))
            parts.Add(share.MediaSubtitle);

        parts.Add(GetAccessSummary(share));

        if (ShowAllUsers && !string.IsNullOrWhiteSpace(share.CreatedByName))
            parts.Add(share.CreatedByName);

        return string.Join(" - ", parts);
    }

    private string GetAccessSummary(MediaShareDto share) => share.MaxAccessCount is { } max
        ? string.Format(L["AccessesOfMax"], share.AccessCount, max)
        : string.Format(L["Accesses"], share.AccessCount);

    private string? GetPictureUrl(MediaShareDto share) =>
        string.IsNullOrEmpty(share.PictureUri)
            ? null
            : ServerService.GetAbsoluteUri($"{share.PictureUri}?size=Small")?.AbsoluteUri;

    private string GetSessionSubtitle(MediaShareSessionDto session)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(session.IpAddress))
            parts.Add(session.IpAddress);

        parts.Add(string.Format(L["LastSeen"], FormatDate(session.LastSeenAt)));

        if (!string.IsNullOrWhiteSpace(session.UserAgent))
            parts.Add(session.UserAgent);

        return string.Join(" - ", parts);
    }

    private static string FormatDate(DateTimeOffset date) =>
        date.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string GetStatusColor(MediaShareStatus status) => status switch
    {
        MediaShareStatus.Active => "success",
        MediaShareStatus.Revoked => "error",
        MediaShareStatus.Suspended => "warning",
        _ => "default"
    };

    private string GetStatusLabel(MediaShareStatus status) => status switch
    {
        MediaShareStatus.Active => L["StatusActive"],
        MediaShareStatus.Expired => L["StatusExpired"],
        MediaShareStatus.Exhausted => L["StatusExhausted"],
        MediaShareStatus.Consumed => L["StatusConsumed"],
        MediaShareStatus.Revoked => L["StatusRevoked"],
        _ => L["StatusSuspended"]
    };

    private string? GetStatusHint(MediaShareStatus status) => status switch
    {
        MediaShareStatus.Exhausted => L["StatusExhaustedHint"].Value,
        MediaShareStatus.Consumed => L["StatusConsumedHint"].Value,
        MediaShareStatus.Suspended => L["StatusSuspendedHint"].Value,
        _ => null
    };

    private static string GetMediaTypeIcon(MediaType type) => type switch
    {
        MediaType.Movie => Phosphor.FilmSlate,
        MediaType.Serie or MediaType.SerieSeason or MediaType.SerieEpisode => Phosphor.Television,
        MediaType.MusicArtist => Phosphor.User,
        _ => Phosphor.MusicNote
    };

    private string GetMediaTypeLabel(MediaType type) => type switch
    {
        MediaType.Movie => L["TypeMovie"],
        MediaType.Serie => L["TypeSerie"],
        MediaType.SerieSeason => L["TypeSeason"],
        MediaType.SerieEpisode => L["TypeEpisode"],
        MediaType.MusicArtist => L["TypeArtist"],
        MediaType.MusicAlbum => L["TypeAlbum"],
        _ => L["TypeTrack"]
    };
}
