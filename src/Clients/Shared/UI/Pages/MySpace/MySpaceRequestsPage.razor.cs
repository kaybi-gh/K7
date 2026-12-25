using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.MySpace;

/// <summary>
/// "My requests": the titles the account asked for and the problems it reported, in one list
/// with a sheet per line. Each kind shows while its feature is on, and what was made while it
/// was on stays listed after it is turned off. Wishes live in the wish collections. It is
/// opened from the menu of the avatar, not from My Space; <see cref="MySpaceRequestsRedirect"/>
/// keeps its former address working. Opening it marks the requests seen
/// (<see cref="MyRequestsNewsService"/>).
/// </summary>
public partial class MySpaceRequestsPage
{
    public const string BasePath = "/requests";

    /// <summary>Name of the query parameter that opens the list filtered on one kind.</summary>
    public const string KindQuery = "kind";

    private static readonly RequestEntryKind[] _kinds = [RequestEntryKind.Request, RequestEntryKind.Problem];

    private static readonly MediaRequestStatus[] _requestStatuses =
    [
        MediaRequestStatus.Pending,
        MediaRequestStatus.Approved,
        MediaRequestStatus.Available,
        MediaRequestStatus.Declined,
        MediaRequestStatus.Failed
    ];

    private readonly CancellationTokenSource _disposal = new();

    // The server answered at least once.
    private bool _read;
    private bool _availabilityFailed;
    private bool _busy;
    private bool _requestsEnabled;
    private bool _issuesEnabled;
    private bool _discoverEnabled;
    private bool _isAdministrator;
    private IDisposable? _viewing;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private K7HubClient HubClient { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private MyRequestsNewsService News { get; set; } = default!;

    /// <summary>Line whose sheet is open. None shows the list, plus the first sheet on wide screens.</summary>
    [Parameter] public string? ItemKey { get; set; }

    private bool NothingEnabled => !_requestsEnabled && !_issuesEnabled;

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    /// <summary>The states the status filter offers: those of the kind picked, else all of them.</summary>
    private IEnumerable<(string Value, string Label)> StatusOptions
    {
        get
        {
            if (Filters.Kind is null or RequestEntryKind.Request)
            {
                foreach (var status in _requestStatuses)
                    yield return (RequestStatusValue(status), GetRequestStatusLabel(status));
            }

            if (Filters.Kind is null or RequestEntryKind.Problem)
            {
                foreach (var status in Enum.GetValues<MediaIssueStatus>())
                    yield return (IssueStatusValue(status), Labels.Status(status));
            }
        }
    }

    private string StatusValue =>
        Filters.IssueStatus is { } issueStatus ? IssueStatusValue(issueStatus)
        : Filters.Status is { } status ? RequestStatusValue(status)
        : "";

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.MyRequests;
    protected override JsonTypeInfo<MyRequestsFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.MyRequestsFilterState;
    protected override MyRequestsFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => ItemKey;

    protected override Task OnInitializedAsync()
    {
        _viewing = News.BeginViewing();
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated += OnMediaIssueUpdated;
        return base.OnInitializedAsync();
    }

    protected override string KeyOf(MediaRequestListEntryDto item) => item.Key;

    protected override PagedListLoader<MediaRequestListEntryDto> CreateLoader(MyRequestsFilterState filters)
    {
        // While requests are off the server lists none of them: they come back with the switch.
        var request = new MediaRequestsPageRequest
        {
            Kind = filters.Kind,
            Status = filters.Status,
            IssueStatus = filters.IssueStatus,
            Search = filters.Search
        };
        return new(
            async (number, size) =>
            {
                var page = await Discovery.GetMyMediaRequestsPageAsync(request, number, size, _disposal.Token);
                _read = true;
                return new PaginatedListDto<MediaRequestListEntryDto>
                {
                    Items = page.Items,
                    TotalCount = page.TotalCount,
                    FilteredByServer = page.FilteredByServer
                };
            },
            KeyOf,
            items => Task.FromResult(MediaRequestList.Apply(items, request, DateTimeOffset.UtcNow, searchRequesters: false)));
    }

    // An older server ignores the key and sends the whole list.
    protected override async Task<MediaRequestListEntryDto?> ReadItemAsync(string key) =>
        (await Discovery.GetMyMediaRequestsPageAsync(new MediaRequestsPageRequest { Key = key }, 1, 1, _disposal.Token))
            .Items.FirstOrDefault(e => e.Key == key);

    protected override IReadOnlyDictionary<string, string?> ToQuery(MyRequestsFilterState filters) => new Dictionary<string, string?>
    {
        [KindQuery] = filters.Kind is { } kind ? RequestKindChip.ToFilterValue(kind) : null,
        ["status"] = filters.Status?.ToString(),
        ["problem"] = filters.IssueStatus?.ToString(),
        ["q"] = filters.Search
    };

    protected override MyRequestsFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseKind(query.GetValueOrDefault(KindQuery)),
        ParseEnum<MediaRequestStatus>(query.GetValueOrDefault("status")),
        ParseEnum<MediaIssueStatus>(query.GetValueOrDefault("problem")),
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(MyRequestsFilterState filters) => filters.Search;

    protected override MyRequestsFilterState WithSearch(MyRequestsFilterState filters, string? search) =>
        filters with { Search = search };

    protected override MyRequestsFilterState ClearFilters(MyRequestsFilterState filters) => new();

    /// <summary>Reads what is switched on: without it the page cannot tell "off" from "down".</summary>
    protected override async Task<bool> CanLoadAsync()
    {
        await LoadIsAdministratorAsync();
        try
        {
            var availability = await Discovery.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _requestsEnabled = availability.RequestsEnabled;
            _issuesEnabled = availability.IssuesEnabled;
            _discoverEnabled = availability.DiscoverEnabled;
            _availabilityFailed = false;
            return !NothingEnabled;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (HttpRequestException)
        {
            _availabilityFailed = true;
            return false;
        }
    }

    // An administrator gets a way to the requests of everybody from their own.
    private async Task LoadIsAdministratorAsync()
    {
        try
        {
            _isAdministrator = await FeatureAccess.GetRoleAsync() == Roles.Administrator;
        }
        catch (Exception)
        {
            _isAdministrator = false;
        }
    }

    public override async ValueTask DisposeAsync()
    {
        _viewing?.Dispose();
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        HubClient.MediaIssueUpdated -= OnMediaIssueUpdated;
        await _disposal.CancelAsync();
        _disposal.Dispose();
        await base.DisposeAsync();
    }

    /// <summary>The address of the list filtered on one kind.</summary>
    public static string KindHref(RequestEntryKind kind) => $"{BasePath}?{KindQuery}={RequestKindChip.ToFilterValue(kind)}";

    private static string RequestStatusValue(MediaRequestStatus status) => $"request:{status}";

    private static string IssueStatusValue(MediaIssueStatus status) => $"issue:{status}";

    // The wishes live in the wish collections: they are not a kind of this list.
    private static RequestEntryKind? ParseKind(string? value) =>
        ParseEnum<RequestEntryKind>(value) is { } kind && _kinds.Contains(kind) ? kind : null;

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string FormatDay(DateTimeOffset value) =>
        value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);

    private static string FormatTitle(string title, int? releaseYear) =>
        releaseYear is { } year ? $"{title} ({year.ToString(CultureInfo.InvariantCulture)})" : title;

    private string? PosterOf(MediaRequestListEntryDto entry) => MediaPictureUrlHelper.ToDisplayUrl(ApiClient, entry.PosterUrl);

    private static string? GetOpenHref(MediaRequestListEntryDto entry) => entry switch
    {
        { Issue: { } issue } => MediaIssueRoutes.CatalogHref(issue),
        { Request: { } request } => ExternalTitleRoutes.Href(request.MediaType, request.ExternalId, request.CatalogMediaId),
        _ => null
    };

    private string GetRequestStatusLabel(MediaRequestStatus status) => L[$"Status{status}"];

    /// <summary>"Seasons 2, 3" or "Whole series" for a request of a series.</summary>
    private string GetSeasonsLabel(MediaRequestDto request) =>
        request.WholeSeries || request.Seasons.Count == 0
            ? L["WholeSeries"]
            : string.Format(L["SeasonsList"], string.Join(", ", request.Seasons));

    private string GetRowSubtitle(MediaRequestListEntryDto entry)
    {
        if (entry.Issue is { } issue)
            return $"{Labels.Problem(issue.Problem)} - {FormatDay(issue.Created)}";

        var requestedOn = entry.Created is { } created ? string.Format(L["RequestedOn"], FormatDay(created)) : "";
        if (entry.Request is { MediaType: MediaType.Serie } serie)
            return $"{GetSeasonsLabel(serie)} - {requestedOn}";

        return string.IsNullOrWhiteSpace(entry.Subtitle) ? requestedOn : $"{entry.Subtitle} - {requestedOn}";
    }

    private Task OnKindChangedAsync(string? value)
    {
        // A state of another kind would leave the list empty.
        var kind = ParseKind(value);
        return ApplyFiltersAsync(Filters with
        {
            Kind = kind,
            Status = kind is null or RequestEntryKind.Request ? Filters.Status : null,
            IssueStatus = kind is null or RequestEntryKind.Problem ? Filters.IssueStatus : null
        });
    }

    private Task OnStatusChangedAsync(string? value) =>
        ApplyFiltersAsync(Filters with
        {
            Status = _requestStatuses.Where(s => RequestStatusValue(s) == value).Select(s => (MediaRequestStatus?)s).FirstOrDefault(),
            IssueStatus = Enum.GetValues<MediaIssueStatus>().Where(s => IssueStatusValue(s) == value).Select(s => (MediaIssueStatus?)s).FirstOrDefault()
        });

    private async Task RetryAsync()
    {
        if (await CanLoadAsync())
            await ReloadAsync();
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status) => Reload();

    private void OnMediaIssueUpdated(Guid issueId, MediaIssueStatus status) => Reload();

    private void Reload() =>
        InvokeAsync(async () =>
        {
            if (_disposal.IsCancellationRequested || Loader is null)
                return;

            await ReloadAsync();
            StateHasChanged();
        }).FireAndForget();

    private Task CancelRequestAsync(MediaRequestDto request) =>
        RunAsync(
            MediaRequestList.OwnRequestKey(request.Id),
            () => Discovery.DeleteMediaRequestAsync(request.Id, _disposal.Token),
            request.RequesterCount > 1 ? L["VoiceWithdrawn"] : L["RequestCanceled"]);

    private Task UnfollowAsync(MediaRequestDto request) =>
        RunAsync(null, () => Discovery.UnfollowArtistAsync(request.Id, _disposal.Token), L["Unfollowed"]);

    private Task CancelIssueAsync(MediaIssueDto issue) =>
        RunAsync(MediaRequestList.IssueKey(issue.Id), () => Discovery.CancelMediaIssueAsync(issue.Id, _disposal.Token), L["IssueCanceled"]);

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

        if (removedKey is not null)
            await ReloadAfterDeleteAsync([removedKey]);
        else
            await ReloadAsync();
    }
}
