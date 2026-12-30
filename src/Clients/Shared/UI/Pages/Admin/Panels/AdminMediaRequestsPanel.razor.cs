using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminMediaRequestsPanel
{
    public const string BasePath = "/admin/requests";

    /// <summary>Name of the query parameter that opens the list filtered on one account (its id, "N" format).</summary>
    public const string RequesterQuery = "requester";

    /// <summary>The page of the administrator's own requests, problems and wishes.</summary>
    public const string MyRequestsPath = MySpace.MySpaceRequestsPage.BasePath;

    /// <summary>Where the client reports sent with the problems are listed.</summary>
    public const string ReportsPath = "/admin/reports";

    /// <summary>Value of the status filter that keeps the titles nobody asked for.</summary>
    public const string WishesOnlyFilter = "wishes-only";

    /// <summary>Prefix of the values of the status filter that pick a state of the problems.</summary>
    public const string IssueStatusPrefix = "issue:";

    private static readonly MediaRequestStatus[] _statuses =
    [
        MediaRequestStatus.Pending,
        MediaRequestStatus.Approved,
        MediaRequestStatus.Available,
        MediaRequestStatus.Declined,
        MediaRequestStatus.Failed
    ];

    private static readonly RequestEntryKind[] _kinds = [RequestEntryKind.Request, RequestEntryKind.Problem, RequestEntryKind.Wish];

    private static readonly int[] _periods = [7, 30, 90];

    private Dictionary<Guid, string> _userNames = [];

    // The server answered at least once: what is switched on is known.
    private bool _read;
    private bool _truncated;
    private bool _requestsEnabled = true;
    private bool _issuesEnabled;
    private bool _refreshing;
    private bool _disposed;
    private Guid? _busyId;

    // The libraries and their destinations, to change the one of a request when approving it.
    // Null when the server could not say: the request is approved as it is.
    private AdminRequestDestinationsDto? _destinations;
    private (Guid RequestId, ApproveMediaRequestRequest Changes)? _approveChanges;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver ReportSaver { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private IUserAdminService Users { get; set; } = default!;

    /// <summary>Line whose sheet is open. None shows the list, plus the first sheet on wide screens.</summary>
    [Parameter] public string? ItemKey { get; set; }

    /// <summary>The list says the features are off only when both are and nothing is left to show.</summary>
    private bool AllDisabled => !_requestsEnabled && !_issuesEnabled;

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    private string StatusValue =>
        Filters.IssueStatus is { } issueStatus ? IssueStatusPrefix + issueStatus : Filters.Status?.ToString() ?? "";

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.AdminRequests;
    protected override JsonTypeInfo<AdminRequestsFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminRequestsFilterState;
    protected override AdminRequestsFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => ItemKey;

    /// <summary>The address of the list filtered on the requests and problems of one account.</summary>
    public static string RequesterHref(Guid userId) => $"{BasePath}?{RequesterQuery}={userId:N}";

    protected override Task OnInitializedAsync()
    {
        // The hub only tells an administrator about their own requests and problems: the
        // refresh button covers those of everybody else.
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated += OnMediaIssueUpdated;
        return base.OnInitializedAsync();
    }

    public override ValueTask DisposeAsync()
    {
        _disposed = true;
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated -= OnMediaIssueUpdated;
        return base.DisposeAsync();
    }

    protected override string KeyOf(MediaRequestListEntryDto item) => item.Key;

    protected override PagedListLoader<MediaRequestListEntryDto> CreateLoader(AdminRequestsFilterState filters)
    {
        var request = new MediaRequestsPageRequest
        {
            Kind = filters.Kind,
            Status = filters.Status,
            IssueStatus = filters.IssueStatus,
            MediaType = filters.MediaType,
            RequesterId = filters.RequesterId,
            PeriodDays = filters.PeriodDays,
            Search = filters.Search,
            Sort = filters.Sort
        };
        return new(
            async (number, size) =>
            {
                var page = await Discovery.GetAdminMediaRequestsPageAsync(request, number, size);
                _read = true;
                _truncated = page.Truncated;
                _requestsEnabled = page.RequestsEnabled;
                _issuesEnabled = page.IssuesEnabled;
                return new PaginatedListDto<MediaRequestListEntryDto>
                {
                    Items = page.Items,
                    TotalCount = page.TotalCount,
                    FilteredByServer = page.FilteredByServer
                };
            },
            KeyOf,
            items => Task.FromResult(MediaRequestList.Apply(items, request, DateTimeOffset.UtcNow, searchRequesters: true)));
    }

    // An older server ignores the key and sends the whole list.
    protected override async Task<MediaRequestListEntryDto?> ReadItemAsync(string key) =>
        (await Discovery.GetAdminMediaRequestsPageAsync(new MediaRequestsPageRequest { Key = key }, 1, 1))
            .Items.FirstOrDefault(e => e.Key == key);

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminRequestsFilterState filters) => new Dictionary<string, string?>
    {
        ["kind"] = filters.Kind is { } kind ? RequestKindChip.ToFilterValue(kind) : null,
        ["status"] = filters.Status?.ToString(),
        ["problem"] = filters.IssueStatus?.ToString(),
        ["type"] = filters.MediaType?.ToString(),
        [RequesterQuery] = filters.RequesterId?.ToString("N"),
        ["days"] = filters.PeriodDays?.ToString(CultureInfo.InvariantCulture),
        ["sort"] = filters.Sort == MediaRequestsOrderingOption.CreatedDesc ? null : filters.Sort.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminRequestsFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseEnum<RequestEntryKind>(query.GetValueOrDefault("kind")),
        ParseEnum<MediaRequestStatus>(query.GetValueOrDefault("status")),
        ParseEnum<MediaIssueStatus>(query.GetValueOrDefault("problem")),
        ParseEnum<MediaType>(query.GetValueOrDefault("type")),
        ParseGuid(query.GetValueOrDefault(RequesterQuery)),
        int.TryParse(query.GetValueOrDefault("days"), CultureInfo.InvariantCulture, out var days) && _periods.Contains(days) ? days : null,
        ParseEnum<MediaRequestsOrderingOption>(query.GetValueOrDefault("sort")) ?? MediaRequestsOrderingOption.CreatedDesc,
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminRequestsFilterState filters) => filters.Search;

    protected override AdminRequestsFilterState WithSearch(AdminRequestsFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminRequestsFilterState ClearFilters(AdminRequestsFilterState filters) => new(Sort: filters.Sort);

    // The account is not remembered: a list silently narrowed to one person misleads.
    protected override AdminRequestsFilterState ToRemember(AdminRequestsFilterState filters) =>
        filters with { RequesterId = null };

    protected override async Task LoadContextAsync()
    {
        var names = UserNames.LoadAsync(Users, S);
        _destinations = await LoadDestinationsAsync();
        _userNames = await names;
    }

    private static string KindValue(RequestEntryKind? kind) => kind is { } value ? RequestKindChip.ToFilterValue(value) : "";

    private Task OnKindChangedAsync(string? value)
    {
        // A state of another kind would leave the list empty.
        var kind = ParseEnum<RequestEntryKind>(value);
        return ApplyFiltersAsync(Filters with
        {
            Kind = kind,
            Status = kind is null or RequestEntryKind.Request ? Filters.Status : null,
            IssueStatus = kind is null or RequestEntryKind.Problem ? Filters.IssueStatus : null
        });
    }

    private Task OnStatusChangedAsync(string? value)
    {
        if (value == WishesOnlyFilter)
            return ApplyFiltersAsync(Filters with { Kind = RequestEntryKind.Wish, Status = null, IssueStatus = null });

        var issueStatus = value?.StartsWith(IssueStatusPrefix, StringComparison.Ordinal) is true
            ? ParseEnum<MediaIssueStatus>(value[IssueStatusPrefix.Length..])
            : null;
        return ApplyFiltersAsync(Filters with
        {
            Status = issueStatus is null ? ParseEnum<MediaRequestStatus>(value) : null,
            IssueStatus = issueStatus
        });
    }

    // The copy of a poster the server keeps has an address of its own; the others are the ones of the provider.
    private string? PosterOf(MediaRequestListEntryDto entry) =>
        entry.Request is null ? entry.PosterUrl : MediaPictureUrlHelper.ToDisplayUrl(ApiClient, entry.PosterUrl);

    /// <summary>A refused request can still be accepted: an administrator may change their mind.</summary>
    // An approved request no service took because its library lost its destination may be
    // approved again, to another library.
    private static bool CanApprove(MediaRequestDto request) =>
        request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Failed or MediaRequestStatus.Declined
        || WaitsForDestination(request);

    /// <summary>Approved, its library lost its destination and no service took it: it waits for an administrator.</summary>
    // A movie already on the server as a special of a series: where, and whether the author may open it.
    private string SpecialNote(CatalogSpecialDto special) =>
        string.Format(
            special.RequesterCanOpen == false ? L["AlreadyAsSpecialHidden"] : L["AlreadyAsSpecial"],
            special.SerieTitle,
            special.EpisodeNumber);

    private static bool WaitsForDestination(MediaRequestDto request) =>
        request is { Status: MediaRequestStatus.Approved, DestinationMissing: true, Fulfiller: null or "" }
        && request.MediaType != MediaType.MusicArtist;

    /// <summary>The server refuses to decline a title that already reached the catalog.</summary>
    private static bool CanDecline(MediaRequestDto request) =>
        request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;

    private static string FormatTitle(string title, int? releaseYear) =>
        releaseYear is { } year ? $"{title} ({year.ToString(CultureInfo.InvariantCulture)})" : title;

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string FormatDay(DateTimeOffset value) =>
        value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);

    private string GetStatusLabel(MediaRequestStatus status) => status switch
    {
        MediaRequestStatus.Pending => L["StatusPending"],
        MediaRequestStatus.Approved => L["StatusApproved"],
        MediaRequestStatus.Declined => L["StatusDeclined"],
        MediaRequestStatus.Available => L["StatusAvailable"],
        MediaRequestStatus.Failed => L["StatusFailed"],
        _ => status.ToString()
    };

    private string GetTypeLabel(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => L["TypeMovie"],
        MediaType.Serie => L["TypeSerie"],
        MediaType.SerieSeason => L["TypeSeason"],
        MediaType.SerieEpisode => L["TypeEpisode"],
        MediaType.MusicAlbum => L["TypeAlbum"],
        MediaType.MusicArtist => L["TypeArtist"],
        MediaType.MusicTrack => L["TypeTrack"],
        _ => mediaType.ToString()
    };

    private string GetReleaseKindsLabel(MediaRequestDto request) =>
        string.Join(", ", request.ReleaseKinds.Select(kind => kind switch
        {
            MusicReleaseKinds.Ep => L["KindEps"].Value,
            MusicReleaseKinds.Single => L["KindSingles"].Value,
            _ => L["KindAlbums"].Value
        }));

    private string GetRequesterName(MediaRequestDto request) =>
        string.IsNullOrWhiteSpace(request.RequestedByName) ? L["UnknownUser"] : request.RequestedByName;

    // Every account waiting for the request, the earliest first: for the administrators only.
    private string GetRequesterNames(MediaRequestDto request) =>
        request.Requesters.Count <= 1
            ? GetRequesterName(request)
            : string.Join(", ", request.Requesters.Select(r => string.IsNullOrWhiteSpace(r.Name) ? L["UnknownUser"].Value : r.Name));

    // What accepted the request: an administrator, the author, the voice of an account, or the threshold.
    private string? GetApprovalLabel(MediaRequestDto request)
    {
        var name = string.IsNullOrWhiteSpace(request.DecidedByName) ? L["UnknownUser"].Value : request.DecidedByName;
        return request.Approval switch
        {
            MediaRequestApproval.Administrator => string.Format(L["ApprovalAdministrator"], name),
            MediaRequestApproval.AutoApproval => string.Format(L["ApprovalAuto"], name),
            MediaRequestApproval.Voice => string.Format(L["ApprovalVoice"], name),
            MediaRequestApproval.Threshold => string.Format(L["ApprovalThreshold"], request.RequesterCount),
            _ => null
        };
    }

    private string GetReporterName(MediaIssueDto issue) =>
        string.IsNullOrWhiteSpace(issue.ReportedByName) ? L["UnknownUser"] : issue.ReportedByName;

    private string GetUserCountLabel(int userCount) => userCount switch
    {
        0 => L["WishCountNone"],
        1 => L["WishCountOne"],
        _ => string.Format(L["WishCount"], userCount)
    };

    /// <summary>
    /// Who asked and when for a request, what and who for a problem, how many accounts wait
    /// for a title nobody asked for.
    /// </summary>
    private string GetRowSubtitle(MediaRequestListEntryDto entry)
    {
        var type = GetTypeLabel(entry.MediaType);
        if (entry.Issue is { } issue)
            return $"{type} - {Labels.Problem(issue.Problem)} - {GetReporterName(issue)} - {FormatDay(issue.Created)}";

        if (entry.SerieFollow is { } follow)
            return $"{type} - {GetFollowKindLabel(follow.Kind)} - {follow.UserName ?? L["UnknownUser"]} - {FormatDay(follow.Created)}";

        if (entry.Request is { MediaType: MediaType.Serie } serieRequest)
            return WithDestination($"{type} - {GetSeasonsLabel(serieRequest)} - {GetRequesterName(serieRequest)} - {FormatDay(serieRequest.Created)}", serieRequest);

        return entry.Request is { } request
            ? WithDestination($"{type} - {GetRequesterName(request)} - {FormatDay(request.Created)}", request)
            : $"{type} - {GetUserCountLabel(entry.WishCount)}";
    }

    /// <summary>"Seasons 2, 3" or "Whole series" for a request of a series.</summary>
    // Where the title goes, after the rest, when the request has a library.
    private static string WithDestination(string text, MediaRequestDto request) =>
        RequestDestinationLabel.Of(request) is { } destination ? $"{text} - {destination}" : text;

    private string GetSeasonsLabel(MediaRequestDto request) =>
        request.WholeSeries || request.Seasons.Count == 0
            ? L["WholeSeries"]
            : string.Format(L["SeasonsList"], string.Join(", ", request.Seasons));

    private string GetFollowKindLabel(SerieFollowKind kind) =>
        kind == SerieFollowKind.Watching ? L["FollowWatching"] : L["FollowUpcoming"];

    private Task ApproveFollowAsync(SerieFollowDto follow) =>
        RunAsync(follow.Id, () => Discovery.ApproveSerieFollowAsync(follow.Id), L["FollowApproved"]);

    private async Task StopFollowAsync(SerieFollowDto follow)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["StopFollowTitle"],
            string.Format(L["StopFollowMessage"], follow.Title),
            yesText: L["StopFollow"],
            cancelText: S["Cancel"]);
        if (confirmed is not true)
            return;

        await RunAsync(follow.Id, () => Discovery.StopSerieFollowAsync(follow.Id), L["FollowStopped"], MediaRequestList.FollowKey(follow.Id));
    }

    private void OpenTitle(MediaRequestListEntryDto entry)
    {
        if (entry.Issue is { } issue)
        {
            if (MediaIssueRoutes.CatalogHref(issue) is { } href)
                Navigation.NavigateTo(href);
            return;
        }

        Navigation.NavigateTo(ExternalTitleRoutes.Href(entry.MediaType, entry.ExternalId, entry.Request?.CatalogMediaId));
    }

    private async Task<AdminRequestDestinationsDto?> LoadDestinationsAsync()
    {
        try
        {
            return await Discovery.GetRequestDestinationsAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The linked local libraries a request of this kind may go to.</summary>
    private IReadOnlyList<AdminDestinationLibraryDto> LinkedLibraries(MediaRequestDto request) =>
        LibraryDestinationRules.LibraryTypeOf(request.MediaType) is { } type && _destinations is not null
            ? [.. _destinations.Libraries.Where(l => l.MediaType == type && !l.IsFederated && l.Destination is not null)
                .OrderByDescending(l => l.Destination!.IsDefault)
                .ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)]
            : [];

    /// <summary>"Library - profile", what the request kept when it was asked.</summary>
    private string GetDestinationLabel(MediaRequestDto request) => RequestDestinationLabel.Of(request) ?? L["DestinationNone"];

    private void SetApproveChanges(Guid requestId, ApproveMediaRequestRequest changes) => _approveChanges = (requestId, changes);

    private async Task RefreshAsync()
    {
        if (_refreshing)
            return;

        _refreshing = true;
        try
        {
            await Task.WhenAll(ReloadAsync(), LoadContextAsync());
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status) => RefreshFromHub();

    private void OnMediaIssueUpdated(Guid issueId, MediaIssueStatus status) => RefreshFromHub();

    private void RefreshFromHub()
    {
        if (_disposed)
            return;

        _ = InvokeAsync(async () =>
        {
            if (_disposed)
                return;

            await RefreshAsync();
            StateHasChanged();
        });
    }

    private Task ApproveAsync(MediaRequestDto request)
    {
        var changes = _approveChanges is { } pending && pending.RequestId == request.Id
            && (pending.Changes.LibraryId is not null || pending.Changes.QualityProfileId is not null)
            ? pending.Changes
            : null;
        return RunAsync(
            request.Id,
            () => changes is null ? Discovery.ApproveMediaRequestAsync(request.Id) : Discovery.ApproveMediaRequestAsync(request.Id, changes),
            L["Approved"]);
    }

    private async Task DeclineAsync(MediaRequestDto request)
    {
        var parameters = new K7DialogParameters<DeclineMediaRequestDialog>
        {
            { x => x.Title, request.Title }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<DeclineMediaRequestDialog>(L["DeclineTitle"], parameters, options);
        var result = await dialog.Result;
        if (result is not { Canceled: false })
            return;

        var reason = result.Data as string;
        await RunAsync(
            request.Id,
            () => Discovery.DeclineMediaRequestAsync(request.Id, string.IsNullOrWhiteSpace(reason) ? null : reason),
            L["Declined"]);
    }

    private async Task UnfollowAsync(MediaRequestDto request)
    {
        // Nothing brings a follow back short of a new request of the member.
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["UnfollowTitle"],
            string.Format(L["UnfollowMessage"], request.Title),
            yesText: L["Unfollow"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        await RunAsync(request.Id, () => Discovery.UnfollowArtistAsync(request.Id), L["Unfollowed"]);
    }

    private async Task DeleteAsync(MediaRequestDto request)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteTitle"],
            string.Format(L["DeleteMessage"], request.Title),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        await RunAsync(request.Id, () => Discovery.DeleteMediaRequestAsync(request.Id), L["Deleted"], MediaRequestList.RequestKey(request.Id));
    }

    private Task ResolveIssueAsync(MediaIssueDto issue) => CloseIssueAsync(issue, resolve: true);

    private Task DismissIssueAsync(MediaIssueDto issue) => CloseIssueAsync(issue, resolve: false);

    /// <summary>Resolving or dismissing asks for an optional note, which the reporter reads.</summary>
    private async Task CloseIssueAsync(MediaIssueDto issue, bool resolve)
    {
        var parameters = new K7DialogParameters<CloseMediaIssueDialog>
        {
            { x => x.Title, issue.Title },
            { x => x.Resolve, resolve }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<CloseMediaIssueDialog>(
            resolve ? L["ResolveIssueTitle"] : L["DismissIssueTitle"], parameters, options);
        var result = await dialog.Result;
        if (result is not { Canceled: false })
            return;

        var note = result.Data as string;
        note = string.IsNullOrWhiteSpace(note) ? null : note;
        await RunAsync(
            issue.Id,
            () => resolve ? Discovery.ResolveMediaIssueAsync(issue.Id, note) : Discovery.DismissMediaIssueAsync(issue.Id, note),
            resolve ? L["IssueResolved"] : L["IssueDismissed"]);
    }

    private Task ReopenIssueAsync(MediaIssueDto issue) =>
        RunAsync(issue.Id, () => Discovery.ReopenMediaIssueAsync(issue.Id), L["IssueReopened"]);

    private async Task DeleteIssueAsync(MediaIssueDto issue)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteIssueTitle"],
            string.Format(L["DeleteIssueMessage"], issue.Title),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        await RunAsync(issue.Id, () => Discovery.DeleteMediaIssueAsync(issue.Id), L["IssueDeleted"], MediaRequestList.IssueKey(issue.Id));
    }

    /// <summary>The playback report sent with a problem, as the archive the reports page offers.</summary>
    private async Task DownloadReportAsync(MediaIssueDto issue)
    {
        if (issue.ClientReportId is not { } reportId || _busyId is not null)
            return;

        _busyId = issue.Id;
        try
        {
            var bytes = await Diagnostics.DownloadDiagnosticReportAsync(reportId);
            await ReportSaver.SaveAsync(bytes, $"k7-report-{reportId:N}.zip");
        }
        catch (Exception)
        {
            // Reports are kept for a short while: an old one may be gone.
            Snackbar.Add(L["ReportGone"], K7Severity.Warning);
        }
        finally
        {
            _busyId = null;
        }
    }

    /// <summary>
    /// Runs one action on a line, then reads the list again: the server owns the new state. A line
    /// that is gone (<paramref name="removedKey"/>) closes its sheet.
    /// </summary>
    private async Task RunAsync(Guid id, Func<Task> action, string successMessage, string? removedKey = null)
    {
        if (_busyId is not null)
            return;

        _busyId = id;
        try
        {
            await action();
            Snackbar.Add(successMessage, K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return;
        }
        finally
        {
            _busyId = null;
        }

        if (removedKey is not null)
            await ReloadAfterDeleteAsync([removedKey]);
        else
            await ReloadAsync();
    }
}
