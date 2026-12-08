using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.MySpace;

/// <summary>
/// "My requests": the titles the account asked for, the problems it reported and the titles it
/// keeps in its watchlist (its wishes), in one list with a sheet per line. Each kind shows while
/// its feature is on, and what was made while it was on stays listed after it is turned off.
/// </summary>
public partial class MySpaceRequestsPage
{
    public const string BasePath = "/my-space/requests";

    /// <summary>The former address of the watchlist, which leads to the wishes of this page.</summary>
    public const string LegacyWatchlistPath = "/my-space/watchlist";

    /// <summary>Name of the query parameter that opens the list filtered on one kind.</summary>
    public const string KindQuery = "kind";

    private static readonly RequestEntryKind[] _kinds = [RequestEntryKind.Request, RequestEntryKind.Problem, RequestEntryKind.Wish];

    private static readonly MediaRequestStatus[] _requestStatuses =
    [
        MediaRequestStatus.Pending,
        MediaRequestStatus.Approved,
        MediaRequestStatus.Available,
        MediaRequestStatus.Declined,
        MediaRequestStatus.Failed
    ];

    private readonly CancellationTokenSource _disposal = new();
    private IReadOnlyList<Entry> _entries = [];
    private bool _loading = true;
    private bool _loadFailed;
    private bool _busy;
    private bool _watchlistEnabled;
    private bool _requestsEnabled;
    private bool _issuesEnabled;
    private bool _discoverEnabled;
    private string? _appliedKind;
    private string _search = "";
    private string _kindFilter = "";
    private string _statusFilter = "";

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Line whose sheet is open. None shows the list, plus the first sheet on wide screens.</summary>
    [Parameter] public string? ItemKey { get; set; }

    /// <summary>Kind the list opens filtered on, from the address.</summary>
    [SupplyParameterFromQuery(Name = KindQuery)] public string? Kind { get; set; }

    private bool NothingEnabled => !_watchlistEnabled && !_requestsEnabled && !_issuesEnabled;

    private bool IsItemOpen => ItemKey is not null && _entries.Any(e => e.Key == ItemKey);

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    /// <summary>The states the status filter offers: those of the kind picked, else all of them.</summary>
    private IEnumerable<(string Value, string Label)> StatusOptions
    {
        get
        {
            if (_kindFilter is "" or "request")
            {
                foreach (var status in _requestStatuses)
                    yield return (RequestStatusValue(status), GetRequestStatusLabel(status));
            }

            if (_kindFilter is "" or "problem")
            {
                foreach (var status in Enum.GetValues<MediaIssueStatus>())
                    yield return (IssueStatusValue(status), Labels.Status(status));
            }
        }
    }

    /// <summary>What the search and the filters leave of the list, the newest first.</summary>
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
                    || (e.Subtitle?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (_kindFilter.Length > 0)
                entries = entries.Where(e => RequestKindChip.ToFilterValue(e.Kind) == _kindFilter);

            if (_statusFilter.Length > 0)
                entries = entries.Where(e => StatusValue(e) == _statusFilter);

            return [.. entries.OrderByDescending(e => e.Created)];
        }
    }

    protected override async Task OnInitializedAsync()
    {
        if (RedirectFromLegacyAddress())
            return;

        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated += OnMediaIssueUpdated;
        await LoadPageAsync();
    }

    protected override void OnParametersSet()
    {
        // A link names one kind: the list opens filtered on it. Moving to a sheet drops the
        // query but keeps the filter, so only a new value changes it.
        if (Kind == _appliedKind)
            return;

        _appliedKind = Kind;
        if (_kinds.Any(kind => RequestKindChip.ToFilterValue(kind) == Kind))
            OnKindFilterChanged(Kind);
    }

    public async ValueTask DisposeAsync()
    {
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated -= OnMediaIssueUpdated;
        await _disposal.CancelAsync();
        _disposal.Dispose();
    }

    /// <summary>The address of the list filtered on one kind.</summary>
    public static string KindHref(RequestEntryKind kind) => $"{BasePath}?{KindQuery}={RequestKindChip.ToFilterValue(kind)}";

    private static string RequestStatusValue(MediaRequestStatus status) => $"request:{status}";

    private static string IssueStatusValue(MediaIssueStatus status) => $"issue:{status}";

    private static string? StatusValue(Entry entry) =>
        entry.Issue is { } issue ? IssueStatusValue(issue.Status)
        : entry.RequestStatus is { } status ? RequestStatusValue(status)
        : null;

    private static string GetHref(Entry entry) => $"{BasePath}/{Uri.EscapeDataString(entry.Key)}";

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string FormatDay(DateTimeOffset value) =>
        value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);

    private static string FormatTitle(string title, int? releaseYear) =>
        releaseYear is { } year ? $"{title} ({year.ToString(CultureInfo.InvariantCulture)})" : title;

    // The server having an artist says nothing of the albums that were asked for: the state
    // of the request stays the one to show.
    private static MediaRequestStatus? ShownStatus(MediaType mediaType, Guid? catalogMediaId, MediaRequestStatus? status) =>
        catalogMediaId is not null && mediaType != MediaType.MusicArtist ? MediaRequestStatus.Available : status;

    /// <summary>One line per request, per reported problem and per wish of the watchlist.</summary>
    private static List<Entry> BuildEntries(
        IReadOnlyList<MediaRequestDto> requests, IReadOnlyList<MediaIssueDto> issues, IReadOnlyList<WatchlistItemDto> wishes)
    {
        var entries = new List<Entry>(requests.Count + issues.Count + wishes.Count);
        entries.AddRange(requests.Select(request => new Entry(
            $"request-{request.Id:N}",
            RequestEntryKind.Request,
            request.MediaType,
            FormatTitle(request.Title, request.ReleaseYear),
            request.Subtitle,
            request.PosterUrl,
            request.Created,
            ShownStatus(request.MediaType, request.CatalogMediaId, request.Status))
        {
            Request = request
        }));
        entries.AddRange(issues.Select(issue => new Entry(
            $"issue-{issue.Id:N}",
            RequestEntryKind.Problem,
            issue.MediaType,
            issue.Title,
            issue.Subtitle,
            null,
            issue.Created,
            null)
        {
            Issue = issue
        }));
        entries.AddRange(wishes.Select(wish => new Entry(
            $"wish-{wish.Id:N}",
            RequestEntryKind.Wish,
            wish.MediaType,
            FormatTitle(wish.Title, wish.ReleaseYear),
            wish.Subtitle,
            wish.PosterUrl,
            wish.AddedAt,
            ShownStatus(wish.MediaType, wish.CatalogMediaId, wish.RequestStatus))
        {
            Wish = wish
        }));
        return entries;
    }

    private static string? GetOpenHref(Entry entry) => entry switch
    {
        { Issue: { } issue } => MediaIssueRoutes.CatalogHref(issue),
        { Request: { } request } => ExternalTitleRoutes.Href(request.MediaType, request.ExternalId, request.CatalogMediaId),
        { Wish: { } wish } => ExternalTitleRoutes.Href(wish.MediaType, wish.ExternalId, wish.CatalogMediaId),
        _ => null
    };

    /// <summary>The line from the address, else the first of the list.</summary>
    private Entry? GetSelected(List<Entry> filtered) =>
        _entries.FirstOrDefault(e => e.Key == ItemKey) ?? filtered.FirstOrDefault();

    private string GetRequestStatusLabel(MediaRequestStatus status) => L[$"Status{status}"];

    private string GetRowSubtitle(Entry entry) => entry switch
    {
        { Issue: { } issue } => $"{Labels.Problem(issue.Problem)} - {FormatDay(issue.Created)}",
        { Kind: RequestEntryKind.Wish } => string.IsNullOrWhiteSpace(entry.Subtitle)
            ? string.Format(L["AddedOn"], FormatDay(entry.Created))
            : $"{entry.Subtitle} - {string.Format(L["AddedOn"], FormatDay(entry.Created))}",
        _ => string.IsNullOrWhiteSpace(entry.Subtitle)
            ? string.Format(L["RequestedOn"], FormatDay(entry.Created))
            : $"{entry.Subtitle} - {string.Format(L["RequestedOn"], FormatDay(entry.Created))}"
    };

    private void OnKindFilterChanged(string? value)
    {
        _kindFilter = value ?? "";

        // A state of another kind would leave the list empty.
        if (_statusFilter.Length > 0 && StatusOptions.All(option => option.Value != _statusFilter))
            _statusFilter = "";
    }

    /// <summary>The former address of the watchlist opens the wishes of this page.</summary>
    private bool RedirectFromLegacyAddress()
    {
        var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
        var path = "/" + Navigation.ToBaseRelativePath(uri.GetLeftPart(UriPartial.Path)).Trim('/');
        if (!path.Equals(LegacyWatchlistPath, StringComparison.OrdinalIgnoreCase))
            return false;

        Navigation.NavigateTo(KindHref(RequestEntryKind.Wish), replace: true);
        return true;
    }

    private async Task RetryAsync()
    {
        _loadFailed = false;
        _loading = true;
        await LoadPageAsync();
    }

    private async Task LoadPageAsync()
    {
        try
        {
            var availability = await Discovery.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _watchlistEnabled = availability.WatchlistEnabled;
            _requestsEnabled = availability.RequestsEnabled;
            _issuesEnabled = availability.IssuesEnabled;
            _discoverEnabled = availability.DiscoverEnabled;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // Without what is switched on the page cannot tell "off" from "down".
            _loadFailed = true;
        }

        _loading = false;
    }

    private async Task LoadAsync()
    {
        try
        {
            // Requests and problems made while they were allowed stay listed after the switch is turned off.
            var requests = await Discovery.GetMyMediaRequestsAsync(_disposal.Token);
            var issues = await Discovery.GetMyMediaIssuesAsync(_disposal.Token);
            var wishes = _watchlistEnabled ? await Discovery.GetMyWatchlistAsync(_disposal.Token) : [];
            _entries = BuildEntries(requests, issues, wishes);
        }
        catch (HttpRequestException)
        {
            // A list that was read stays on screen. With none, the page says the server failed
            // instead of saying the account asked for nothing.
            if (_entries.Count == 0)
                _loadFailed = true;
            else
                Snackbar.Add(L["LoadFailed"], K7Severity.Error);
        }
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status) => Reload();

    private void OnMediaIssueUpdated(Guid issueId, MediaIssueStatus status) => Reload();

    private void Reload() =>
        InvokeAsync(async () =>
        {
            if (_disposal.IsCancellationRequested)
                return;

            try
            {
                await LoadAsync();
            }
            catch (OperationCanceledException)
            {
                return;
            }

            StateHasChanged();
        }).FireAndForget();

    private Task CancelRequestAsync(MediaRequestDto request) =>
        RunAsync($"request-{request.Id:N}", () => Discovery.DeleteMediaRequestAsync(request.Id, _disposal.Token), L["RequestCanceled"]);

    private Task UnfollowAsync(MediaRequestDto request) =>
        RunAsync(null, () => Discovery.UnfollowArtistAsync(request.Id, _disposal.Token), L["Unfollowed"]);

    private Task CancelIssueAsync(MediaIssueDto issue) =>
        RunAsync($"issue-{issue.Id:N}", () => Discovery.CancelMediaIssueAsync(issue.Id, _disposal.Token), L["IssueCanceled"]);

    private Task RemoveWishAsync(WatchlistItemDto wish) =>
        RunAsync($"wish-{wish.Id:N}", () => Discovery.RemoveFromWatchlistAsync(wish.MediaType, wish.ExternalId, _disposal.Token), L["WishRemoved"]);

    /// <summary>
    /// Runs one action, then reads the list again: the server owns the new state. A line that
    /// is gone (<paramref name="removedKey"/>) closes its sheet.
    /// </summary>
    private async Task RunAsync(string? removedKey, Func<Task> action, string successMessage)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await action();
            Snackbar.Add(successMessage, K7Severity.Success);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }
        finally
        {
            _busy = false;
        }

        await LoadAsync();
        if (removedKey is not null && ItemKey == removedKey)
            Navigation.NavigateTo(BasePath);
    }

    /// <summary>One line of the list: a request, a reported problem or a wish of the watchlist.</summary>
    private sealed record Entry(
        string Key,
        RequestEntryKind Kind,
        MediaType MediaType,
        string Title,
        string? Subtitle,
        string? PosterUrl,
        DateTimeOffset Created,
        MediaRequestStatus? RequestStatus)
    {
        public MediaRequestDto? Request { get; init; }
        public MediaIssueDto? Issue { get; init; }
        public WatchlistItemDto? Wish { get; init; }
    }
}
