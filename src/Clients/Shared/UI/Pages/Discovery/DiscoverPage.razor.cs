using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class DiscoverPage : IDisposable
{
    private const int MinQueryLength = 2;

    // A filtered row with a couple of titles looks broken in a carousel: it is left out.
    private const int MinFilteredRowSize = 3;

    private readonly CancellationTokenSource _disposal = new();
    private IReadOnlyList<DiscoveryRowDto> _rows = [];
    private IReadOnlyList<DiscoveryRowDto> _visibleRows = [];
    private IReadOnlyList<ExternalTitleDto> _searchResults = [];
    private IReadOnlyList<ExternalTitleDto> _visibleResults = [];
    private MediaType? _mediaFilter;
    private string? _query;
    private bool _isLoading = true;
    private bool _enabled;
    private bool _watchlistEnabled;
    private bool _searchLoading;
    private int _searchVersion;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    private IReadOnlyList<ButtonGroupOption<MediaType?>> MediaOptions =>
    [
        new(null, L["TabAll"]),
        new(MediaType.Movie, L["TabMovies"]),
        new(MediaType.Serie, L["TabSeries"])
    ];

    private bool IsSearching => (_query?.Trim().Length ?? 0) >= MinQueryLength;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _enabled = availability.DiscoverEnabled;
            _watchlistEnabled = availability.WatchlistEnabled;
            if (_enabled)
                _rows = await DiscoveryService.GetDiscoveryRowsAsync(_disposal.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // The page then shows as empty: the rows depend on a service outside the server.
            _rows = [];
        }

        ApplyMediaFilter();
        _isLoading = false;
        PerfTrace.Mark("Discover", "ready");
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
    }

    private async Task OnQueryDebouncedAsync(string? value)
    {
        _query = value;
        var version = ++_searchVersion;
        if (!IsSearching)
        {
            _searchResults = [];
            _searchLoading = false;
            ApplyMediaFilter();
            return;
        }

        _searchLoading = true;
        StateHasChanged();

        IReadOnlyList<ExternalTitleDto> results = [];
        try
        {
            results = await DiscoveryService.SearchExternalTitlesAsync(value!.Trim(), _disposal.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
        }

        // A slower answer to an older query must not replace a newer one.
        if (version != _searchVersion)
            return;

        _searchResults = results;
        _searchLoading = false;
        ApplyMediaFilter();
    }

    private void OnMediaFilterChanged(MediaType? mediaType)
    {
        _mediaFilter = mediaType;
        ApplyMediaFilter();
    }

    // The tabs narrow what the server sent: rows keep their reason and lose the other kind.
    private void ApplyMediaFilter()
    {
        if (_mediaFilter is not { } mediaType)
        {
            _visibleRows = _rows;
            _visibleResults = _searchResults;
            return;
        }

        _visibleRows = _rows
            .Select(row => row with { Items = row.Items.Where(title => title.MediaType == mediaType).ToList() })
            .Where(row => row.Items.Count >= MinFilteredRowSize)
            .ToList();
        _visibleResults = _searchResults.Where(title => title.MediaType == mediaType).ToList();
    }

    // The tab of the page carries over: browsing from the series tab opens the series.
    private string BrowseHref(
        MediaType? mediaType = null,
        ExternalBrowsePeriod period = ExternalBrowsePeriod.Any,
        ExternalBrowseSort sort = ExternalBrowseSort.Popularity,
        string? genreName = null) =>
        DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery
        {
            MediaType = mediaType ?? _mediaFilter ?? MediaType.Movie,
            Period = period,
            Sort = sort,
            GenreName = genreName
        });

    // Only the rows the Browse view can list in full lead to it: the others are about one
    // title or one person, which it has no filter for.
    private string? SeeAllHref(DiscoveryRowDto row) => row.Kind switch
    {
        DiscoveryRowKinds.Trending => BrowseHref(),
        DiscoveryRowKinds.Upcoming => BrowseHref(period: ExternalBrowsePeriod.Upcoming),
        DiscoveryRowKinds.BecauseYouLike when !string.IsNullOrWhiteSpace(row.Subject) => BrowseHref(genreName: row.Subject),
        _ => null
    };

    private string RowTitle(DiscoveryRowDto row) => row.Kind switch
    {
        DiscoveryRowKinds.BecauseYouWatched => string.Format(L["RowBecauseYouWatched"], row.Subject),
        DiscoveryRowKinds.MoreFromPerson => string.Format(L["RowMoreFromPerson"], row.Subject),
        DiscoveryRowKinds.BecauseYouLike => string.Format(L["RowBecauseYouLike"], row.Subject),
        DiscoveryRowKinds.Trakt => L["RowTrakt"],
        DiscoveryRowKinds.Upcoming => L["RowUpcoming"],
        _ => L["RowTrending"]
    };

    private static string Key(ExternalTitleDto title) => $"{ExternalTitleRoutes.ToKind(title.MediaType)}-{title.ExternalId}";
}
