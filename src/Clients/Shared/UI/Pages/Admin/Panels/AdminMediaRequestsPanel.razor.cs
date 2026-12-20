using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared;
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

    public const string SortNewest = "newest";
    public const string SortOldest = "oldest";
    public const string SortMostWanted = "most-wanted";

    /// <summary>The requests the most accounts wait for first: what to fetch first when storage is short.</summary>
    public const string SortMostRequested = "most-requested";
    public const string SortTitle = "title";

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

    private IReadOnlyList<Entry> _entries = [];
    private IReadOnlyList<KeyValuePair<string, string>> _requesters = [];
    private bool _loading = true;
    private bool _loadFailed;
    private bool _truncated;
    private bool _requestsEnabled = true;
    private bool _issuesEnabled;
    private string? _appliedRequester;
    private bool _refreshing;
    private bool _disposed;
    private Guid? _busyId;

    // The libraries and their destinations, to change the one of a request when approving it.
    // Null when the server could not say: the request is approved as it is.
    private AdminRequestDestinationsDto? _destinations;
    private (Guid RequestId, ApproveMediaRequestRequest Changes)? _approveChanges;

    private string _search = "";
    private bool _filtersOpen;
    private string _kindFilter = "";
    private string _statusFilter = "";
    private string _typeFilter = "";
    private string _requesterFilter = "";
    private int _periodDays;
    private string _sort = SortNewest;
    private string? _rememberedFilters;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver ReportSaver { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;

    /// <summary>Line whose sheet is open. None shows the list, plus the first sheet on wide screens.</summary>
    [Parameter] public string? ItemKey { get; set; }

    /// <summary>Account the list opens filtered on, from the address.</summary>
    [SupplyParameterFromQuery(Name = RequesterQuery)] public string? Requester { get; set; }

    private bool HasActiveFilter =>
        _kindFilter.Length > 0 || _statusFilter.Length > 0 || _typeFilter.Length > 0 || _requesterFilter.Length > 0 || _periodDays > 0;

    private bool IsItemOpen => ItemKey is not null && _entries.Any(e => e.Key == ItemKey);

    /// <summary>The list says the features are off only when both are and nothing is left to show.</summary>
    private bool AllDisabled => !_requestsEnabled && !_issuesEnabled;

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    /// <summary>What the search, the filters and the sort leave of the list.</summary>
    private List<Entry> FilteredEntries
    {
        get
        {
            IEnumerable<Entry> entries = _entries;

            var search = _search.Trim();
            if (search.Length > 0)
            {
                entries = entries.Where(e =>
                    e.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (e.Subtitle?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (e.UserName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (_kindFilter.Length > 0)
                entries = entries.Where(e => RequestKindChip.ToFilterValue(e.Kind) == _kindFilter);

            if (_statusFilter == WishesOnlyFilter)
                entries = entries.Where(e => e.Kind == RequestEntryKind.Wish);
            else if (_statusFilter.StartsWith(IssueStatusPrefix, StringComparison.Ordinal)
                     && Enum.TryParse<MediaIssueStatus>(_statusFilter[IssueStatusPrefix.Length..], out var issueStatus))
                entries = entries.Where(e => e.Issue?.Status == issueStatus);
            else if (Enum.TryParse<MediaRequestStatus>(_statusFilter, out var status))
                entries = entries.Where(e => e.Issue is null && e.Status == status);

            if (Enum.TryParse<MediaType>(_typeFilter, out var mediaType))
                entries = entries.Where(e => FamilyOf(e.MediaType) == mediaType);

            // A title nobody asked for has no requester and no date: these two filters leave it out.
            if (_requesterFilter.Length > 0)
                entries = entries.Where(e => e.UserIds.Any(userId => userId.ToString("N") == _requesterFilter));

            if (_periodDays > 0)
            {
                var since = DateTimeOffset.UtcNow.AddDays(-_periodDays);
                entries = entries.Where(e => e.Created is { } created && created >= since);
            }

            // Whatever the order of the dates, the titles without a request come after the others.
            var sorted = _sort switch
            {
                SortOldest => entries
                    .OrderBy(e => e.Created is null)
                    .ThenBy(e => e.Created)
                    .ThenByDescending(e => e.WishCount),
                SortMostWanted => entries
                    .OrderByDescending(e => e.WishCount)
                    .ThenByDescending(e => e.Created),
                SortMostRequested => entries
                    .OrderByDescending(e => e.Request?.RequesterCount ?? 0)
                    .ThenByDescending(e => e.WishCount)
                    .ThenByDescending(e => e.Created),
                SortTitle => entries
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(e => e.ReleaseYear),
                _ => entries
                    .OrderBy(e => e.Created is null)
                    .ThenByDescending(e => e.Created)
                    .ThenByDescending(e => e.WishCount)
            };

            return [.. sorted];
        }
    }

    /// <summary>The address of the list filtered on the requests and problems of one account.</summary>
    public static string RequesterHref(Guid userId) => $"{BasePath}?{RequesterQuery}={userId:N}";

    protected override async Task OnInitializedAsync()
    {
        RestoreFilters();

        // The hub only tells an administrator about their own requests and problems: the
        // refresh button covers those of everybody else.
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated += OnMediaIssueUpdated;
        await LoadAsync();
        _loading = false;
    }

    protected override void OnParametersSet()
    {
        // A link names one account: the list opens filtered on it. Moving to a sheet drops the
        // query but keeps the filter, so only a new value changes it.
        if (Requester == _appliedRequester)
            return;

        _appliedRequester = Requester;
        if (Guid.TryParse(Requester, out var userId))
        {
            _requesterFilter = userId.ToString("N");
            _filtersOpen = true;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated -= OnMediaIssueUpdated;
    }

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

    /// <summary>The type the type filter files a media under: a season or an episode with its series, a track with the albums.</summary>
    private static MediaType FamilyOf(MediaType mediaType) => mediaType switch
    {
        MediaType.SerieSeason or MediaType.SerieEpisode => MediaType.Serie,
        MediaType.MusicTrack => MediaType.MusicAlbum,
        _ => mediaType
    };

    private static string GetHref(Entry entry) => $"{BasePath}/{Uri.EscapeDataString(entry.Key)}";

    private static string IssueKey(Guid issueId) => $"issue-{issueId:N}";

    private static string FollowKey(Guid followId) => $"follow-{followId:N}";

    /// <summary>
    /// One line per title: each request, with the number of accounts that also keep its title
    /// in their wishes, then the wished titles nobody asked for, then each
    /// reported problem.
    /// </summary>
    private List<Entry> BuildEntries(AdminMediaRequestsDto data)
    {
        var demand = new Dictionary<(MediaType, string), WishDemandDto>();
        foreach (var item in data.Demand)
            demand[(item.MediaType, item.ExternalId)] = item;

        var entries = new List<Entry>(data.Requests.Count + data.Demand.Count + data.Issues.Count + data.SerieFollows.Count);
        var requested = new HashSet<(MediaType, string)>();
        foreach (var request in data.Requests)
        {
            var title = (request.MediaType, request.ExternalId);
            requested.Add(title);
            entries.Add(new Entry(
                request.Id.ToString("N"),
                request.MediaType,
                request.ExternalId,
                request.Title,
                request.ReleaseYear,
                request.Subtitle,
                MediaPictureUrlHelper.ToDisplayUrl(ApiClient, request.PosterUrl ?? demand.GetValueOrDefault(title)?.PosterUrl),
                request,
                demand.GetValueOrDefault(title)?.UserCount ?? 0,
                request.Status));
        }

        foreach (var item in data.Demand)
        {
            if (requested.Contains((item.MediaType, item.ExternalId)))
                continue;

            entries.Add(new Entry(
                $"{ExternalTitleRoutes.ToKind(item.MediaType)}-{item.ExternalId}",
                item.MediaType,
                item.ExternalId,
                item.Title,
                item.ReleaseYear,
                item.Subtitle,
                item.PosterUrl,
                null,
                item.UserCount,
                item.RequestStatus));
        }

        // The follows of series: the ones waiting for an administrator come first from the server.
        foreach (var follow in data.SerieFollows)
        {
            entries.Add(new Entry(
                FollowKey(follow.Id),
                MediaType.Serie,
                follow.ExternalId,
                follow.Title,
                null,
                null,
                follow.PosterUrl,
                null,
                0,
                follow.IsActive ? MediaRequestStatus.Approved : MediaRequestStatus.Pending)
            {
                SerieFollow = follow
            });
        }

        foreach (var issue in data.Issues)
        {
            entries.Add(new Entry(
                IssueKey(issue.Id),
                issue.MediaType,
                "",
                issue.Title,
                null,
                issue.Subtitle,
                null,
                null,
                0,
                null)
            {
                Issue = issue
            });
        }

        return entries;
    }

    /// <summary>The line from the address, else the first of the list.</summary>
    private Entry? GetSelected(List<Entry> filtered) =>
        _entries.FirstOrDefault(e => e.Key == ItemKey) ?? filtered.FirstOrDefault();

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
    private string GetRowSubtitle(Entry entry)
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

        var done = await RunAsync(follow.Id, () => Discovery.StopSerieFollowAsync(follow.Id), L["FollowStopped"]);
        if (done && ItemKey == FollowKey(follow.Id))
            Navigation.NavigateTo(BasePath);
    }

    protected override void OnAfterRender(bool firstRender) => RememberFilters();

    private string CurrentFilters =>
        $"{_kindFilter}|{_statusFilter}|{_typeFilter}|{_periodDays.ToString(CultureInfo.InvariantCulture)}|{_sort}";

    // The filters and the order last left on this device come back. The account is not
    // remembered: it comes from a link, and a list silently narrowed to one person misleads.
    private void RestoreFilters()
    {
        try
        {
            _rememberedFilters = DeviceStorage.Get(PreferenceKeys.ADMIN_REQUESTS_FILTERS);
        }
        catch (Exception)
        {
            // A storage the device cannot read only loses the remembered filters.
            return;
        }

        var parts = (_rememberedFilters ?? "").Split('|');
        if (parts.Length != 5)
            return;

        if (parts[0] is "request" or "problem" or "wish")
            _kindFilter = parts[0];
        if (parts[1] == WishesOnlyFilter
            || Enum.TryParse<MediaRequestStatus>(parts[1], out _)
            || (parts[1].StartsWith(IssueStatusPrefix, StringComparison.Ordinal)
                && Enum.TryParse<MediaIssueStatus>(parts[1][IssueStatusPrefix.Length..], out _)))
        {
            _statusFilter = parts[1];
        }

        if (Enum.TryParse<MediaType>(parts[2], out _))
            _typeFilter = parts[2];
        if (int.TryParse(parts[3], CultureInfo.InvariantCulture, out var days) && _periods.Contains(days))
            _periodDays = days;
        if (parts[4] is SortNewest or SortOldest or SortMostWanted or SortMostRequested or SortTitle)
            _sort = parts[4];

        // A state that does not go with the kind would leave the list empty.
        OnKindFilterChanged(_kindFilter);
        _rememberedFilters = CurrentFilters;
    }

    private void RememberFilters()
    {
        var filters = CurrentFilters;
        if (filters == _rememberedFilters)
            return;

        // Nothing chosen and nothing kept: there is nothing to write.
        var untouched = $"|||0|{SortNewest}";
        if (_rememberedFilters is null && filters == untouched)
        {
            _rememberedFilters = filters;
            return;
        }

        _rememberedFilters = filters;
        try
        {
            DeviceStorage.Set(PreferenceKeys.ADMIN_REQUESTS_FILTERS, filters);
        }
        catch (Exception)
        {
            // A full or private-mode storage must not break the page.
        }
    }

    private void ResetFilters()
    {
        _kindFilter = "";
        _statusFilter = "";
        _typeFilter = "";
        _requesterFilter = "";
        _periodDays = 0;
    }

    private void OnKindFilterChanged(string? value)
    {
        _kindFilter = value ?? "";

        // A state of another kind would leave the list empty.
        if (_statusFilter.Length == 0)
            return;

        var issueState = _statusFilter.StartsWith(IssueStatusPrefix, StringComparison.Ordinal);
        var keeps = _kindFilter switch
        {
            "problem" => issueState,
            "request" => !issueState && _statusFilter != WishesOnlyFilter,
            "wish" => _statusFilter == WishesOnlyFilter,
            _ => true
        };
        if (!keeps)
            _statusFilter = "";
    }

    private void OpenTitle(Entry entry)
    {
        if (entry.Issue is { } issue)
        {
            if (MediaIssueRoutes.CatalogHref(issue) is { } href)
                Navigation.NavigateTo(href);
            return;
        }

        Navigation.NavigateTo(ExternalTitleRoutes.Href(entry.MediaType, entry.ExternalId, entry.Request?.CatalogMediaId));
    }

    private async Task<bool> LoadAsync()
    {
        try
        {
            var result = await Discovery.GetAdminMediaRequestsAsync();
            _destinations = await LoadDestinationsAsync();
            _loadFailed = false;
            _truncated = result.RequestsTruncated;
            _requestsEnabled = result.RequestsEnabled;
            _issuesEnabled = result.IssuesEnabled;
            _entries = BuildEntries(result);
            _requesters =
            [
                .. result.Requests
                    .SelectMany(r => r.Requesters.Count > 0
                        ? r.Requesters.Select(p => (RequestedByUserId: p.UserId, Name: string.IsNullOrWhiteSpace(p.Name) ? L["UnknownUser"].Value : p.Name))
                        : [(r.RequestedByUserId, Name: GetRequesterName(r))])
                    .Concat(result.Issues.Select(i => (RequestedByUserId: i.ReportedByUserId, Name: GetReporterName(i))))
                    .GroupBy(r => r.RequestedByUserId)
                    .Select(g => new KeyValuePair<string, string>(g.Key.ToString("N"), g.First().Name))
                    .OrderBy(r => r.Value, StringComparer.CurrentCultureIgnoreCase)
            ];

            // A requester whose last request is gone no longer filters anything.
            if (_requesterFilter.Length > 0 && _requesters.All(r => r.Key != _requesterFilter))
                _requesterFilter = "";

            return true;
        }
        catch (Exception ex)
        {
            // A list that was read stays on screen. With none, the page says the server failed
            // instead of saying nobody asked for anything.
            _loadFailed = _entries.Count == 0;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return false;
        }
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
            await LoadAsync();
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
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        var done = await RunAsync(request.Id, () => Discovery.DeleteMediaRequestAsync(request.Id), L["Deleted"]);

        // The sheet of a request that is gone has nothing to show: back to the list.
        if (done && ItemKey == request.Id.ToString("N"))
            Navigation.NavigateTo(BasePath);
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
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        var done = await RunAsync(issue.Id, () => Discovery.DeleteMediaIssueAsync(issue.Id), L["IssueDeleted"]);
        if (done && ItemKey == IssueKey(issue.Id))
            Navigation.NavigateTo(BasePath);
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

    /// <summary>Runs one action on a line, then reads the list again: the server owns the new state.</summary>
    private async Task<bool> RunAsync(Guid id, Func<Task> action, string successMessage)
    {
        if (_busyId is not null)
            return false;

        _busyId = id;
        try
        {
            await action();
            Snackbar.Add(successMessage, K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return false;
        }
        finally
        {
            _busyId = null;
        }

        await LoadAsync();
        return true;
    }

    /// <summary>One line of the list: a request, a title that is only wished, or a reported problem.</summary>
    private sealed record Entry(
        string Key,
        MediaType MediaType,
        string ExternalId,
        string Title,
        int? ReleaseYear,
        string? Subtitle,
        string? PosterUrl,
        MediaRequestDto? Request,
        int WishCount,
        MediaRequestStatus? Status)
    {
        public MediaIssueDto? Issue { get; init; }

        /// <summary>Set on the line of a follow of a series.</summary>
        public SerieFollowDto? SerieFollow { get; init; }

        public RequestEntryKind Kind =>
            Issue is not null ? RequestEntryKind.Problem
            : Request is not null || SerieFollow is not null ? RequestEntryKind.Request
            : RequestEntryKind.Wish;

        /// <summary>When the request was made or the problem reported. None for a title that is only wished.</summary>
        public DateTimeOffset? Created => Request?.Created ?? Issue?.Created ?? SerieFollow?.Created;

        public Guid? UserId => Request?.RequestedByUserId ?? Issue?.ReportedByUserId ?? SerieFollow?.UserId;

        /// <summary>The accounts of the line: every account waiting for a request, the reporter of a problem, the author of a follow.</summary>
        public IEnumerable<Guid> UserIds =>
            Request is { Requesters.Count: > 0 } request ? request.Requesters.Select(r => r.UserId)
            : UserId is { } userId ? [userId]
            : [];

        public string? UserName => Request?.RequestedByName ?? Issue?.ReportedByName ?? SerieFollow?.UserName;
    }
}
