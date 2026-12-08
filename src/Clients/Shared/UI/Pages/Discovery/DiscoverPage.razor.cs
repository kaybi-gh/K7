using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Services;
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

    // The search, in the address of the page.
    private const string SearchParameter = "q";

    private readonly CancellationTokenSource _disposal = new();
    private IReadOnlyList<DiscoveryRowDto> _rows = [];
    private IReadOnlyList<DiscoveryRowDto> _musicRows = [];
    private IReadOnlyList<DiscoveryRowDto> _visibleRows = [];
    private IReadOnlyList<ExternalTitleDto> _searchResults = [];
    private IReadOnlyList<ExternalTitleDto> _visibleResults = [];
    private IReadOnlyList<ResultSection> _resultSections = [];
    private MediaType? _mediaFilter;
    private DiscoveryAvailabilityDto _availability = new();
    private string? _query;
    private string? _settledQuery;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _enabled;
    private bool _wishesEnabled;
    private bool _searchLoading;
    private bool _searchPending;
    private bool _musicRowsLoading;
    private int _searchVersion;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>The kinds of title suggested to this account. A kind the server switched off has no entry.</summary>
    private IReadOnlyList<ButtonGroupOption<MediaType?>> MediaOptions
    {
        get
        {
            var options = new List<ButtonGroupOption<MediaType?>>(4) { new(null, L["TabAll"]) };
            if (_availability.MovieDiscoverEnabled)
                options.Add(new(MediaType.Movie, L["TabMovies"]));
            if (_availability.SerieDiscoverEnabled)
                options.Add(new(MediaType.Serie, L["TabSeries"]));
            if (_availability.MusicDiscoverEnabled)
                options.Add(new(MediaType.MusicAlbum, L["TabMusic"]));
            return options;
        }
    }

    // With one kind only there is nothing to choose between.
    private bool ShowsMediaFilter => MediaOptions.Count > 2;

    private bool HasVideoRows => _availability.MovieDiscoverEnabled || _availability.SerieDiscoverEnabled;

    // The selector has one entry for music: it stands for the artists and for their albums.
    private bool MusicOnly => _mediaFilter == MediaType.MusicAlbum;

    private bool IsSearching => (_query?.Trim().Length ?? 0) >= MinQueryLength;

    // The results on screen answer what the field holds now.
    private bool SearchSettled => string.Equals(_settledQuery, _query?.Trim(), StringComparison.Ordinal);

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task RetryAsync()
    {
        _isLoading = true;
        _loadFailed = false;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _availability = availability;
            _enabled = availability.DiscoverEnabled;
            // Wishes are a kind of collection: the menu of a card follows the right to keep collections.
            _wishesEnabled = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // Without what is switched on the page cannot tell "off" from "down": it says the
            // server failed and offers to try again.
            _loadFailed = true;
            _isLoading = false;
            return;
        }

        try
        {
            if (_enabled && HasVideoRows)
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

        // The sources of music are slower: the page shows without them and adds them when they answer.
        if (_enabled && _availability.MusicDiscoverEnabled)
        {
            _musicRowsLoading = true;
            LoadMusicRowsAsync().FireAndForget();
        }

        // Coming back from the page of a title finds the search as it was left: the address keeps it.
        if (_enabled && ReadQueryFromAddress() is { } query)
            await OnQueryDebouncedAsync(query);
    }

    private string? ReadQueryFromAddress()
    {
        var query = new Uri(Navigation.Uri).Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = pair.IndexOf('=');
            if (cut > 0 && pair[..cut] == SearchParameter)
            {
                var text = Uri.UnescapeDataString(pair[(cut + 1)..].Replace('+', ' ')).Trim();
                return text.Length >= MinQueryLength ? text : null;
            }
        }

        return null;
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
    }

    private async Task LoadMusicRowsAsync()
    {
        IReadOnlyList<DiscoveryRowDto> rows = [];
        try
        {
            rows = await DiscoveryService.GetMusicDiscoveryRowsAsync(_disposal.Token) ?? [];
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
        }

        if (_disposal.IsCancellationRequested)
            return;

        _musicRows = rows;
        _musicRowsLoading = false;
        ApplyMediaFilter();
        await InvokeAsync(StateHasChanged);
    }

    private async Task OnQueryDebouncedAsync(string? value)
    {
        _query = value;
        var version = ++_searchVersion;
        _settledQuery = null;
        Navigation.NavigateTo(
            Navigation.GetUriWithQueryParameter(SearchParameter, IsSearching ? value!.Trim() : null), replace: true);
        if (!IsSearching)
        {
            _searchResults = [];
            _searchLoading = false;
            _searchPending = false;
            ApplyMediaFilter();
            return;
        }

        _searchLoading = true;
        _searchPending = false;
        StateHasChanged();

        // Movies and series come from one source, music from another: each is asked only when
        // the selector shows it, and one failing does not hide the other.
        var text = value!.Trim();
        try
        {
            var videos = MusicOnly
                ? Task.FromResult<IReadOnlyList<ExternalTitleDto>>([])
                : SearchSafelyAsync(() => DiscoveryService.SearchExternalTitlesAsync(text, _disposal.Token));
            var music = _mediaFilter is null || MusicOnly
                ? SearchSafelyAsync(() => DiscoveryService.SearchExternalMusicAsync(text, _disposal.Token))
                : Task.FromResult<IReadOnlyList<ExternalTitleDto>>([]);

            // The first source to answer shows its titles without waiting for the other.
            var first = await Task.WhenAny(videos, music);
            if (version != _searchVersion)
                return;

            if (first == videos && !music.IsCompleted && (await videos).Count > 0)
            {
                _searchResults = await videos;
                _searchLoading = false;
                _searchPending = true;
                ApplyMediaFilter();
                StateHasChanged();
            }

            var results = (IReadOnlyList<ExternalTitleDto>)[.. await videos, .. await music];

            // A slower answer to an older query must not replace a newer one.
            if (version != _searchVersion)
                return;

            _searchResults = results;
            _searchLoading = false;
            _searchPending = false;
            _settledQuery = text;
            ApplyMediaFilter();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task<IReadOnlyList<ExternalTitleDto>> SearchSafelyAsync(Func<Task<IReadOnlyList<ExternalTitleDto>>> search)
    {
        try
        {
            return await search();
        }
        catch (HttpRequestException)
        {
            return [];
        }
    }

    private async Task OnMediaFilterChangedAsync(MediaType? mediaType)
    {
        _mediaFilter = mediaType;
        ApplyMediaFilter();

        // What was searched depends on the selector: the search runs again for the new one.
        if (IsSearching)
            await OnQueryDebouncedAsync(_query);
    }

    // The tabs narrow what the server sent: rows keep their reason and lose the other kind.
    private void ApplyMediaFilter()
    {
        IReadOnlyList<DiscoveryRowDto> rows = [.. _rows, .. _musicRows];
        if (_mediaFilter is null)
        {
            _visibleRows = rows;
            _visibleResults = _searchResults;
        }
        else
        {
            _visibleRows = rows
                .Select(row => row with { Items = row.Items.Where(IsShown).ToList() })
                .Where(row => row.Items.Count >= MinFilteredRowSize)
                .ToList();
            _visibleResults = _searchResults.Where(IsShown).ToList();
        }

        _resultSections = ToSections(_visibleResults);
    }

    // What was found, one kind after the other, each in the order its source gave.
    private IReadOnlyList<ResultSection> ToSections(IReadOnlyList<ExternalTitleDto> results) =>
        new[]
            {
                new ResultSection("movies", L["TabMovies"], results.Where(t => t.MediaType == MediaType.Movie).ToList()),
                new ResultSection("series", L["TabSeries"], results.Where(t => t.MediaType == MediaType.Serie).ToList()),
                new ResultSection("artists", L["SectionArtists"], results.Where(t => t.MediaType == MediaType.MusicArtist).ToList()),
                new ResultSection("albums", L["SectionAlbums"], results.Where(t => t.MediaType == MediaType.MusicAlbum).ToList())
            }
            .Where(section => section.Items.Count > 0)
            .ToList();

    private bool IsShown(ExternalTitleDto title) =>
        MusicOnly ? ExternalTitleRoutes.IsMusic(title.MediaType) : title.MediaType == _mediaFilter;

    // The tab of the page carries over: browsing from the series tab opens the series.
    private string BrowseHref(
        MediaType? mediaType = null,
        ExternalBrowsePeriod period = ExternalBrowsePeriod.Any,
        ExternalBrowseSort sort = ExternalBrowseSort.Popularity,
        string? genreName = null) =>
        DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery
        {
            MediaType = mediaType ?? (MusicOnly ? null : _mediaFilter) ?? MediaType.Movie,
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
        DiscoveryRowKinds.MusicFromYourArtists => L["RowMusicFromYourArtists"],
        DiscoveryRowKinds.MusicSimilarArtists => string.Format(L["RowMusicSimilarArtists"], row.Subject),
        DiscoveryRowKinds.MusicGaps => L["RowMusicGaps"],
        DiscoveryRowKinds.MusicNewReleases => L["RowMusicNewReleases"],
        DiscoveryRowKinds.MusicTrendingAlbums => L["RowMusicTrendingAlbums"],
        DiscoveryRowKinds.MusicTrendingArtists => L["RowMusicTrendingArtists"],
        _ => L["RowTrending"]
    };

    private sealed record ResultSection(string Key, string Title, IReadOnlyList<ExternalTitleDto> Items);

    private static string Key(ExternalTitleDto title) => $"{ExternalTitleRoutes.ToKind(title.MediaType)}-{title.ExternalId}";
}
