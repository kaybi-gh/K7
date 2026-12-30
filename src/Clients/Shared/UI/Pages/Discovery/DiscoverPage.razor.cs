using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Discovery;

/// <summary>
/// Titles the server does not have, one kind at a time: movies, series or music. The kind is in
/// the address (<c>?kind=</c>), so going back finds the same tab, and the device remembers the
/// last one for the next visit. Only the rows of the tab shown are asked for. The search looks
/// in every kind the account has, the kind of the tab first.
/// </summary>
public partial class DiscoverPage : IDisposable
{
    private const int MinQueryLength = 2;

    // The search and the tab, in the address of the page.
    private const string SearchParameter = "q";
    private const string KindParameter = "kind";

    private readonly CancellationTokenSource _disposal = new();

    // The rows of each tab already read: coming back to a tab does not ask again.
    private readonly Dictionary<MediaType, IReadOnlyList<DiscoveryRowDto>> _rowsByKind = [];
    private IReadOnlyList<MediaType> _kinds = [];
    private MediaType? _kind;
    private IReadOnlyList<DiscoveryRowDto> _rows = [];
    private IReadOnlyList<ExternalTitleDto> _searchResults = [];
    private IReadOnlyList<ResultSection> _resultSections = [];
    private string? _query;
    private string? _settledQuery;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _enabled;
    private bool _wishesEnabled;
    private IReadOnlyList<MediaRequestQuotaStatusDto> _quotas = [];
    private bool _rowsLoading;
    private MediaCardVariant SkeletonVariant =>
        _kind is MediaType.MusicAlbum or MediaType.MusicArtist ? MediaCardVariant.Cover : MediaCardVariant.Poster;
    private bool _searchLoading;
    private bool _searchPending;
    private int _searchVersion;
    private int _rowsVersion;
    private bool _hubActive;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;

    private bool _showSeeAll;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Inject] private IFeedHubHostService FeedHub { get; set; } = default!;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    private bool HasVideo => _kinds.Contains(MediaType.Movie) || _kinds.Contains(MediaType.Serie);

    private bool HasMusic => _kinds.Contains(MediaType.MusicAlbum);

    private bool IsSearching => (_query?.Trim().Length ?? 0) >= MinQueryLength;

    // The results on screen answer what the field holds now.
    private bool SearchSettled => string.Equals(_settledQuery, _query?.Trim(), StringComparison.Ordinal);

    protected override Task OnInitializedAsync()
    {
        _hubActive = IsHubActive();
        FeedHub.Changed += OnFeedHubChanged;
        return LoadAsync();
    }

    // Kept mounted while a title is open (FeedHubPageHost): the back button finds the rows, the
    // search and the scroll as they were. A link that brings the page back with another tab or
    // another search in its address is followed.
    private bool IsHubActive() => FeedHub.IsHubRouteActive && FeedHub.ActiveKey == FeedHubKey.Discover;

    private void OnFeedHubChanged()
    {
        var active = IsHubActive();
        var becameActive = active && !_hubActive;
        _hubActive = active;
        if (becameActive)
            InvokeAsync(OnHubBecameActiveAsync).FireAndForget();
    }

    private async Task OnHubBecameActiveAsync()
    {
        await FollowAddressAsync();
        // The settings may have changed since: the page was only hidden.
        _showSeeAll = await ReadShowSeeAllAsync();
        StateHasChanged();
        // Back from a title: the card that opened it takes the focus again, not the first control.
        await Task.Delay(50);
        try
        {
            await JSRuntime.InvokeAsync<bool>("K7.restoreHubCardFocus");
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task FollowAddressAsync()
    {
        if (_isLoading || _loadFailed || !_enabled || _disposal.IsCancellationRequested)
            return;

        if (DiscoverKinds.Parse(ReadAddressParameter(KindParameter)) is { } kind && kind != _kind && _kinds.Contains(kind))
            await OnKindChangedAsync(kind);
        else
            WriteKindToAddress();

        var query = ReadAddressParameter(SearchParameter);
        if (!string.Equals(query, IsSearching ? _query!.Trim() : null, StringComparison.Ordinal))
        {
            _query = query;
            await OnQueryDebouncedAsync(query);
        }

        StateHasChanged();
    }

    // A request sent from a card uses the quota: the reminder reads it again. A failure keeps what it showed.
    private async Task RefreshQuotasAsync()
    {
        try
        {
            _quotas = (await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token)).Quotas;
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
        }
    }

    // A failure keeps what the page showed: the link is only a shortcut.
    private async Task<bool> ReadShowSeeAllAsync()
    {
        try
        {
            return (await DiscoveryService.GetDiscoveryPreferencesAsync(_disposal.Token))?.ShowSeeAll ?? false;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            return _showSeeAll;
        }
    }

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
            var showSeeAll = ReadShowSeeAllAsync();
            var availability = await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token);
            _showSeeAll = await showSeeAll;
            _enabled = availability.DiscoverEnabled;
            _quotas = availability.Quotas;
            _kinds = DiscoverKinds.Available(
                availability.MovieDiscoverEnabled, availability.SerieDiscoverEnabled, availability.MusicDiscoverEnabled);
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

        // The tab of the address (going back), else the one this device last opened, else the first.
        _kind = DiscoverKinds.Resolve(
            _kinds,
            DiscoverKinds.Parse(ReadAddressParameter(KindParameter)),
            DiscoverKinds.Parse(ReadStoredKind()));
        WriteKindToAddress();
        _isLoading = false;
        PerfTrace.Mark("Discover", "ready");

        if (_enabled && _kind is { } kind)
        {
            // Coming back from the page of a title finds the search as it was left: the address keeps it.
            if (ReadAddressParameter(SearchParameter) is { Length: >= MinQueryLength } query)
                OnQueryDebouncedAsync(query).FireAndForget();

            await ShowRowsAsync(kind);
        }
    }

    /// <summary>
    /// The address always names the tab shown, also when it was taken from the device or is
    /// the first one, or when the address named a tab the account does not have: a link or a
    /// reload then opens the same tab. It replaces the address in place, so the history gets
    /// no entry; the search stays in it.
    /// </summary>
    private void WriteKindToAddress()
    {
        if (!_enabled || _kind is not { } kind)
            return;

        var segment = DiscoverKinds.ToSegment(kind);
        if (!string.Equals(ReadAddressParameter(KindParameter), segment, StringComparison.Ordinal))
            Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(KindParameter, segment), replace: true);
    }

    private string? ReadStoredKind()
    {
        try
        {
            return DeviceStorage.Get(PreferenceKeys.DISCOVER_KIND);
        }
        catch (Exception)
        {
            // A storage the device cannot read only loses the remembered tab.
            return null;
        }
    }

    private string? ReadAddressParameter(string name)
    {
        var query = new Uri(Navigation.Uri).Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = pair.IndexOf('=');
            if (cut > 0 && pair[..cut] == name)
            {
                var text = Uri.UnescapeDataString(pair[(cut + 1)..].Replace('+', ' ')).Trim();
                return text.Length > 0 ? text : null;
            }
        }

        return null;
    }

    public void Dispose()
    {
        FeedHub.Changed -= OnFeedHubChanged;
        _disposal.Cancel();
        _disposal.Dispose();
    }

    private async Task OnKindChangedAsync(MediaType kind)
    {
        if (kind == _kind || !_kinds.Contains(kind))
            return;

        _kind = kind;
        DeviceStorage.Set(PreferenceKeys.DISCOVER_KIND, DiscoverKinds.ToSegment(kind));
        WriteKindToAddress();

        // The search covers every kind: only the order of its sections follows the tab.
        _resultSections = ToSections(_searchResults);
        await ShowRowsAsync(kind);
    }

    /// <summary>
    /// The rows of one tab: movies and series from the provider of titles, music from its own
    /// provider, which is slower. A failure shows the tab as empty: the rows depend on services
    /// outside the server.
    /// </summary>
    private async Task ShowRowsAsync(MediaType kind)
    {
        var version = ++_rowsVersion;
        if (_rowsByKind.TryGetValue(kind, out var known))
        {
            _rows = known;
            _rowsLoading = false;
            return;
        }

        _rows = [];
        _rowsLoading = true;
        StateHasChanged();

        IReadOnlyList<DiscoveryRowDto> rows;
        try
        {
            rows = kind == MediaType.MusicAlbum
                ? await DiscoveryService.GetMusicDiscoveryRowsAsync(_disposal.Token) ?? []
                : await DiscoveryService.GetDiscoveryRowsAsync(kind, _disposal.Token) ?? [];
            _rowsByKind[kind] = rows;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            rows = [];
        }

        // Another tab was picked meanwhile: its rows are the ones to show.
        if (version != _rowsVersion || _disposal.IsCancellationRequested)
            return;

        _rows = rows;
        _rowsLoading = false;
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
            _resultSections = [];
            _searchLoading = false;
            _searchPending = false;
            return;
        }

        _searchLoading = true;
        _searchPending = false;
        await InvokeAsync(StateHasChanged);

        // Movies and series come from one source, music from another: each is asked when the
        // account has that kind, and one failing does not hide the other.
        var text = value!.Trim();
        try
        {
            var videos = HasVideo
                ? SearchSafelyAsync(() => DiscoveryService.SearchExternalTitlesAsync(text, _disposal.Token))
                : Task.FromResult<IReadOnlyList<ExternalTitleDto>>([]);
            var music = HasMusic
                ? SearchSafelyAsync(() => DiscoveryService.SearchExternalMusicAsync(text, _disposal.Token))
                : Task.FromResult<IReadOnlyList<ExternalTitleDto>>([]);

            // The first source to answer shows its titles without waiting for the other.
            var first = await Task.WhenAny(videos, music);
            if (version != _searchVersion)
                return;

            var other = first == videos ? music : videos;
            if (!other.IsCompleted && (await first).Count > 0)
            {
                _searchResults = await first;
                _resultSections = ToSections(_searchResults);
                _searchLoading = false;
                _searchPending = true;
                await InvokeAsync(StateHasChanged);
            }

            var results = (IReadOnlyList<ExternalTitleDto>)[.. await videos, .. await music];

            // A slower answer to an older query must not replace a newer one.
            if (version != _searchVersion)
                return;

            _searchResults = results;
            _resultSections = ToSections(results);
            _searchLoading = false;
            _searchPending = false;
            _settledQuery = text;
            await InvokeAsync(StateHasChanged);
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

    /// <summary>
    /// What was found, one section per kind the account has, each in the order its source gave:
    /// the sections of the tab first, then the others in their usual order.
    /// </summary>
    private IReadOnlyList<ResultSection> ToSections(IReadOnlyList<ExternalTitleDto> results)
    {
        var sections = new List<ResultSection>(4);
        if (_kinds.Contains(MediaType.Movie))
            sections.Add(new ResultSection("movies", MediaType.Movie, L["TabMovies"], [.. results.Where(t => t.MediaType == MediaType.Movie)]));
        if (_kinds.Contains(MediaType.Serie))
            sections.Add(new ResultSection("series", MediaType.Serie, L["TabSeries"], [.. results.Where(t => t.MediaType == MediaType.Serie)]));
        if (HasMusic)
        {
            sections.Add(new ResultSection("artists", MediaType.MusicAlbum, L["SectionArtists"], [.. results.Where(t => t.MediaType == MediaType.MusicArtist)]));
            sections.Add(new ResultSection("albums", MediaType.MusicAlbum, L["SectionAlbums"], [.. results.Where(t => t.MediaType == MediaType.MusicAlbum)]));
        }

        return
        [
            .. sections
                .Where(section => section.Items.Count > 0)
                .OrderBy(section => section.Kind == _kind ? 0 : 1)
        ];
    }

    // The tab of the page carries over: browsing from the series tab opens the series, from
    // the music tab the albums.
    private string BrowseHref(
        ExternalBrowsePeriod period = ExternalBrowsePeriod.Any,
        string? genreName = null)
    {
        var kind = _kind ?? MediaType.Movie;
        return DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery
        {
            MediaType = kind,
            Period = period,
            Sort = DiscoverBrowseRoutes.DefaultSort(kind),
            GenreName = genreName
        });
    }

    // Only the rows the Browse view can list in full lead to it: the others are about one
    // title or one person, which it has no filter for. The music rows have none either.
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

    /// <summary>One kind of title found by the search. <see cref="Kind"/> is the tab it belongs to.</summary>
    private sealed record ResultSection(string Key, MediaType Kind, string Title, IReadOnlyList<ExternalTitleDto> Items);

    private static string Key(ExternalTitleDto title) => $"{ExternalTitleRoutes.ToKind(title.MediaType)}-{title.ExternalId}";
}
