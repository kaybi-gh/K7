using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class DiscoverBrowsePage : IDisposable
{
    // The select needs a value for "no choice": the provider has no genre and no year named so.
    private const string NoGenre = "";
    private const int NoYear = 0;

    private const int FirstYear = 1950;

    // The grid asks for more when it is scrolled: enough pages are read at once for the first
    // screen to scroll, on a wide window too.
    private const int FirstLoadPages = 3;

    // Pages read on top of the usual ones to make up for the titles a page left out.
    private const int MaxMakeUpPages = 5;

    private readonly CancellationTokenSource _disposal = new();
    private List<ExternalTitleDto> _items = [];
    private IReadOnlyList<ExternalGenreDto> _genres = [];
    private List<ButtonGroupOption<MediaType>> _mediaTypeOptions = [];
    private List<int> _years = [];
    private BrowseView<ExternalTitleDto>? _browseView;
    private MediaType _mediaType = MediaType.Movie;
    private string _genreId = NoGenre;
    private string? _genreName;
    private ExternalBrowsePeriod _period;
    private ExternalBrowseSort _sort;
    private int _year = NoYear;
    private bool _descending = true;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _enabled;
    private bool _watchlistEnabled;
    private bool _hasMore;
    private int _page;
    private int _loadVersion;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        _mediaTypeOptions =
        [
            new ButtonGroupOption<MediaType>(MediaType.Movie, L["Movies"]),
            new ButtonGroupOption<MediaType>(MediaType.Serie, L["Series"])
        ];

        var lastYear = DateTime.UtcNow.Year + ExternalBrowseRules.YearsAhead;
        _years = [.. Enumerable.Range(FirstYear, lastYear - FirstYear + 1).Reverse()];

        ReadAddress();
        await LoadAsync();
    }

    private async Task RetryAsync()
    {
        _loadFailed = false;
        _isLoading = true;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _enabled = availability.DiscoverEnabled;
            _watchlistEnabled = availability.WatchlistEnabled;
            if (!_enabled)
            {
                _isLoading = false;
                return;
            }

            await LoadGenresAsync();
            await ReloadAsync(updateAddress: false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            // Without what is switched on the page cannot tell "off" from "down".
            _loadFailed = true;
            _isLoading = false;
        }
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
    }

    // A row of Discover opens the view already narrowed: the address says to what.
    private void ReadAddress()
    {
        var query = DiscoverBrowseRoutes.Parse(Navigation.Uri);
        _mediaType = query.MediaType;
        _period = query.Period;
        _sort = query.Sort;
        _descending = query.Descending;
        _year = query.Year is { } year && _years.Contains(year) ? year : NoYear;
        _genreId = query.GenreId ?? NoGenre;
        _genreName = query.GenreName;
    }

    private async Task LoadGenresAsync()
    {
        try
        {
            _genres = await DiscoveryService.GetExternalGenresAsync(_mediaType, _disposal.Token);
        }
        catch (HttpRequestException)
        {
            _genres = [];
        }

        // A row about a genre knows its name, not the identifier the provider gives it.
        if (_genreName is { } name)
        {
            _genreId = _genres.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))?.Id ?? NoGenre;
            _genreName = null;
        }
        else if (_genreId != NoGenre && _genres.All(g => g.Id != _genreId))
        {
            _genreId = NoGenre;
        }
    }

    private async Task OnMediaTypeChangedAsync(MediaType mediaType)
    {
        if (mediaType == _mediaType)
            return;

        // Movies and series do not share their genres: the same name is looked up in the other list.
        _genreName = _genres.FirstOrDefault(g => g.Id == _genreId)?.Name;
        _genreId = NoGenre;
        _mediaType = mediaType;
        await LoadGenresAsync();
        await ReloadAsync();
    }

    private Task OnGenreChangedAsync(string? genreId)
    {
        _genreId = genreId ?? NoGenre;
        return ReloadAsync();
    }

    private Task OnPeriodChangedAsync(ExternalBrowsePeriod period)
    {
        _period = period;
        return ReloadAsync();
    }

    private Task OnYearChangedAsync(int year)
    {
        _year = year;
        return ReloadAsync();
    }

    private Task OnSortChangedAsync(DiscoverBrowseSortChoice choice)
    {
        _sort = choice.Sort;
        _descending = choice.Descending;
        return ReloadAsync();
    }

    private async Task ReloadAsync(bool updateAddress = true)
    {
        var version = ++_loadVersion;
        _isLoading = true;
        _items = [];
        _page = 0;
        _hasMore = true;
        StateHasChanged();

        if (updateAddress)
            Navigation.NavigateTo(DiscoverBrowseRoutes.Href(CurrentQuery()), replace: true);

        var items = new List<ExternalTitleDto>();
        var missing = 0;
        for (var i = 0; _hasMore && (i < FirstLoadPages || (missing > 0 && i < FirstLoadPages + MaxMakeUpPages)); i++)
        {
            var page = await ReadPageAsync(_page + 1);

            // A slower answer to older filters must not replace the newer ones.
            if (version != _loadVersion)
                return;

            if (page is null)
            {
                _hasMore = false;
                break;
            }

            _page = page.Page;
            _hasMore = page.HasMore;
            var before = items.Count;
            Append(items, page.Items);

            // A page past the usual ones pays back with what it brings.
            missing += i < FirstLoadPages ? page.Hidden : page.Hidden - (items.Count - before);
        }

        _items = items;
        _isLoading = false;
        StateHasChanged();
    }

    private async Task LoadMoreAsync()
    {
        if (_isLoading || !_hasMore)
            return;

        // The grid is given a new list each time: it does not watch the one it has.
        var version = _loadVersion;
        var items = new List<ExternalTitleDto>(_items);
        var missing = 0;
        for (var i = 0; _hasMore && (i == 0 || (missing > 0 && i <= MaxMakeUpPages)); i++)
        {
            var page = await ReadPageAsync(_page + 1);
            if (version != _loadVersion)
                return;

            if (page is null)
            {
                _hasMore = false;
                break;
            }

            _page = page.Page;
            _hasMore = page.HasMore;
            var before = items.Count;
            Append(items, page.Items);
            missing += i == 0 ? page.Hidden : page.Hidden - (items.Count - before);
        }

        _items = items;

        // The view calls this from its own scroll: the page has to render to hand the list over.
        StateHasChanged();
        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private async Task<ExternalBrowsePageDto?> ReadPageAsync(int page)
    {
        try
        {
            return await DiscoveryService.BrowseExternalTitlesAsync(
                new ExternalBrowseRequest
                {
                    MediaType = _mediaType,
                    GenreId = _genreId == NoGenre ? null : _genreId,
                    Period = _period,
                    Year = _year == NoYear ? null : _year,
                    Sort = _sort,
                    Descending = _descending,
                    Page = page
                },
                _disposal.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    // The provider can list a title on two pages when its order moves between two reads.
    private static void Append(List<ExternalTitleDto> items, IReadOnlyList<ExternalTitleDto> more)
    {
        var known = items.Select(Key).ToHashSet();
        items.AddRange(more.Where(title => known.Add(Key(title))));
    }

    private DiscoverBrowseQuery CurrentQuery() => new()
    {
        MediaType = _mediaType,
        GenreId = _genreId == NoGenre ? null : _genreId,
        Period = _period,
        Year = _year == NoYear ? null : _year,
        Sort = _sort,
        Descending = _descending
    };

    // A title the server has says so on its card, which then leads to the catalog.
    private static MediaRequestStatus? Status(ExternalTitleDto title) =>
        title.RequestStatus ?? (title.CatalogMediaId is not null ? MediaRequestStatus.Available : null);

    private static string Key(ExternalTitleDto title) => $"{ExternalTitleRoutes.ToKind(title.MediaType)}-{title.ExternalId}";
}
