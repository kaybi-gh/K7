using System.Globalization;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminMediaRequestsPanel
{
    public const string BasePath = "/admin/requests";

    /// <summary>The former address of the page, which still leads to it.</summary>
    public const string LegacyBasePath = "/admin/media-requests";

    /// <summary>Name of the query parameter that opens the list filtered on one account (its id, "N" format).</summary>
    public const string RequesterQuery = "requester";
    public const string WatchlistPath = "/my-space/watchlist";

    /// <summary>Value of the status filter that keeps the titles nobody asked for.</summary>
    public const string WatchlistOnlyFilter = "watchlist-only";

    public const string SortNewest = "newest";
    public const string SortOldest = "oldest";
    public const string SortMostWanted = "most-wanted";
    public const string SortTitle = "title";

    private static readonly MediaRequestStatus[] _statuses =
    [
        MediaRequestStatus.Pending,
        MediaRequestStatus.Approved,
        MediaRequestStatus.Available,
        MediaRequestStatus.Declined,
        MediaRequestStatus.Failed
    ];

    private static readonly int[] _periods = [7, 30, 90];

    private IReadOnlyList<Entry> _entries = [];
    private IReadOnlyList<KeyValuePair<string, string>> _requesters = [];
    private bool _loading = true;
    private bool _loadFailed;
    private bool _truncated;
    private bool _requestsEnabled = true;
    private string? _appliedRequester;
    private bool _refreshing;
    private bool _disposed;
    private Guid? _busyId;

    private string _search = "";
    private bool _filtersOpen;
    private string _statusFilter = "";
    private string _typeFilter = "";
    private string _requesterFilter = "";
    private int _periodDays;
    private string _sort = SortNewest;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Title whose sheet is open. None shows the list, plus the first sheet on wide screens.</summary>
    [Parameter] public string? ItemKey { get; set; }

    /// <summary>Account the list opens filtered on, from the address.</summary>
    [SupplyParameterFromQuery(Name = RequesterQuery)] public string? Requester { get; set; }

    private bool HasActiveFilter =>
        _statusFilter.Length > 0 || _typeFilter.Length > 0 || _requesterFilter.Length > 0 || _periodDays > 0;

    private bool IsItemOpen => ItemKey is not null && _entries.Any(e => e.Key == ItemKey);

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
                    || (e.Request?.RequestedByName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (_statusFilter == WatchlistOnlyFilter)
                entries = entries.Where(e => e.Request is null);
            else if (Enum.TryParse<MediaRequestStatus>(_statusFilter, out var status))
                entries = entries.Where(e => e.Status == status);

            if (Enum.TryParse<MediaType>(_typeFilter, out var mediaType))
                entries = entries.Where(e => e.MediaType == mediaType);

            // A title nobody asked for has no requester and no date: these two filters leave it out.
            if (_requesterFilter.Length > 0)
                entries = entries.Where(e => e.Request is { } request && request.RequestedByUserId.ToString("N") == _requesterFilter);

            if (_periodDays > 0)
            {
                var since = DateTimeOffset.UtcNow.AddDays(-_periodDays);
                entries = entries.Where(e => e.Request is { } request && request.Created >= since);
            }

            // Whatever the order of the dates, the titles without a request come after the requests.
            var sorted = _sort switch
            {
                SortOldest => entries
                    .OrderBy(e => e.Request is null)
                    .ThenBy(e => e.Request?.Created)
                    .ThenByDescending(e => e.WatchlistCount),
                SortMostWanted => entries
                    .OrderByDescending(e => e.WatchlistCount)
                    .ThenByDescending(e => e.Request?.Created),
                SortTitle => entries
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(e => e.ReleaseYear),
                _ => entries
                    .OrderBy(e => e.Request is null)
                    .ThenByDescending(e => e.Request?.Created)
                    .ThenByDescending(e => e.WatchlistCount)
            };

            return [.. sorted];
        }
    }

    /// <summary>The address of the list filtered on the requests of one account.</summary>
    public static string RequesterHref(Guid userId) => $"{BasePath}?{RequesterQuery}={userId:N}";

    protected override async Task OnInitializedAsync()
    {
        RedirectFromLegacyAddress();

        // The hub only tells an administrator about their own requests: the refresh button
        // covers the requests of everybody else.
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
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
    }

    /// <summary>A refused request can still be accepted: an administrator may change their mind.</summary>
    private static bool CanApprove(MediaRequestDto request) =>
        request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Failed or MediaRequestStatus.Declined;

    /// <summary>The server refuses to decline a title that already reached the catalog.</summary>
    private static bool CanDecline(MediaRequestDto request) =>
        request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;

    private static string FormatTitle(string title, int? releaseYear) =>
        releaseYear is { } year ? $"{title} ({year.ToString(CultureInfo.InvariantCulture)})" : title;

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string FormatDay(DateTimeOffset value) =>
        value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);

    private static string GetTypeIcon(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => Phosphor.Television,
        MediaType.MusicAlbum => Phosphor.VinylRecord,
        MediaType.MusicArtist => Phosphor.MicrophoneStage,
        _ => Phosphor.FilmSlate
    };

    private static string GetHref(Entry entry) => $"{BasePath}/{Uri.EscapeDataString(entry.Key)}";

    /// <summary>
    /// One line per title: each request, with the number of accounts that also keep its title
    /// in their watchlist, then the titles of the watchlists nobody asked for.
    /// </summary>
    private static List<Entry> BuildEntries(AdminMediaRequestsDto data)
    {
        var demand = new Dictionary<(MediaType, string), WatchlistDemandDto>();
        foreach (var item in data.Demand)
            demand[(item.MediaType, item.ExternalId)] = item;

        var entries = new List<Entry>(data.Requests.Count + data.Demand.Count);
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
                request.PosterUrl ?? demand.GetValueOrDefault(title)?.PosterUrl,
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

        return entries;
    }

    /// <summary>The title from the address, else the first of the list.</summary>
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
        MediaType.MusicAlbum => L["TypeAlbum"],
        MediaType.MusicArtist => L["TypeArtist"],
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

    private string GetUserCountLabel(int userCount) => userCount switch
    {
        0 => L["WatchlistCountNone"],
        1 => L["WatchlistCountOne"],
        _ => string.Format(L["WatchlistCount"], userCount)
    };

    /// <summary>Who asked and when for a request, how many accounts wait for a title nobody asked for.</summary>
    private string GetRowSubtitle(Entry entry)
    {
        var type = GetTypeLabel(entry.MediaType);
        return entry.Request is { } request
            ? $"{type} - {GetRequesterName(request)} - {FormatDay(request.Created)}"
            : $"{type} - {GetUserCountLabel(entry.WatchlistCount)}";
    }

    /// <summary>The former address leads to the new one, the sheet and the query kept.</summary>
    private void RedirectFromLegacyAddress()
    {
        var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
        var path = "/" + Navigation.ToBaseRelativePath(uri.GetLeftPart(UriPartial.Path)).Trim('/');
        if (!path.Equals(LegacyBasePath, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(LegacyBasePath + "/", StringComparison.OrdinalIgnoreCase))
            return;

        Navigation.NavigateTo(BasePath + path[LegacyBasePath.Length..] + uri.Query, replace: true);
    }

    private void ResetFilters()
    {
        _statusFilter = "";
        _typeFilter = "";
        _requesterFilter = "";
        _periodDays = 0;
    }

    private void OpenTitle(Entry entry) =>
        Navigation.NavigateTo(ExternalTitleRoutes.Href(entry.MediaType, entry.ExternalId, entry.Request?.CatalogMediaId));

    private async Task<bool> LoadAsync()
    {
        try
        {
            var result = await Discovery.GetAdminMediaRequestsAsync();
            _loadFailed = false;
            _truncated = result.RequestsTruncated;
            _requestsEnabled = result.RequestsEnabled;
            _entries = BuildEntries(result);
            _requesters =
            [
                .. result.Requests
                    .GroupBy(r => r.RequestedByUserId)
                    .Select(g => new KeyValuePair<string, string>(g.Key.ToString("N"), GetRequesterName(g.First())))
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

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status)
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

    private Task ApproveAsync(MediaRequestDto request) =>
        RunAsync(request, () => Discovery.ApproveMediaRequestAsync(request.Id), L["Approved"]);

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
            request,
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

        await RunAsync(request, () => Discovery.UnfollowArtistAsync(request.Id), L["Unfollowed"]);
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

        var done = await RunAsync(request, () => Discovery.DeleteMediaRequestAsync(request.Id), L["Deleted"]);

        // The sheet of a request that is gone has nothing to show: back to the list.
        if (done && ItemKey == request.Id.ToString("N"))
            Navigation.NavigateTo(BasePath);
    }

    /// <summary>Runs one action on a request, then reads the list again: the server owns the new state.</summary>
    private async Task<bool> RunAsync(MediaRequestDto request, Func<Task> action, string successMessage)
    {
        if (_busyId is not null)
            return false;

        _busyId = request.Id;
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

    /// <summary>One title of the list: a request, or a title that is only kept in watchlists.</summary>
    private sealed record Entry(
        string Key,
        MediaType MediaType,
        string ExternalId,
        string Title,
        int? ReleaseYear,
        string? Subtitle,
        string? PosterUrl,
        MediaRequestDto? Request,
        int WatchlistCount,
        MediaRequestStatus? Status);
}
