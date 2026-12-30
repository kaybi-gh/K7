using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.Shared.UI.Pages;

public partial class ExplorePage : IDisposable
{
    [Parameter] public Guid? LibraryGroupId { get; set; }

    /// <summary>Where the Discover card leads. Discover belongs to Explore.</summary>
    public const string DiscoverPath = "/discover";

    private const int SkeletonCards = 3;

    [Inject] private ISocialUserService SocialUserService { get; set; } = default!;
    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private IFeedHubHostService FeedHub { get; set; } = default!;
    [Inject] private ICardPagesHubEvents HubEvents { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthenticationState { get; set; } = default!;

    private List<LibraryGroupDto> _libraryGroups = [];
    private Dictionary<Guid, int> _titleCounts = [];
    private LibraryGroupDto? _activeGroup;
    private bool _loading = true;
    private bool _showSocialDirectory;
    private bool _canDiscover;
    private DiscoveryCardDto? _discoveryCard;
    private GeneralPreferencesDto _generalPreferences = new();
    private CardPageLayoutDto _layout = new();
    private Guid? _loadedGroupId;
    private string? _userId;
    private bool _hubActive;

    private string PageTitleText => _activeGroup is not null
        ? $"{_activeGroup.Title} - {L["PageTitle"]}"
        : L["PageTitle"];

    private List<CardPageEntryDto> Cards
    {
        get
        {
            var isNative = DeviceService.GetClientType() != ClientType.Web;
            var available = CardPageCards.Default(CardPage.Explore, _libraryGroups.Select(group => group.Id))
                .Where(card => card switch
                {
                    CardPageCards.Discover => _canDiscover,
                    CardPageCards.Users => _showSocialDirectory,
                    _ => true
                });
            return
            [
                .. CardPageCards.Arrange(_layout, available)
                    .Where(entry => !entry.Hidden && (entry.Item is null || CustomNavRoutes.IsItemAvailableForClient(entry.Item, isNative)))
            ];
        }
    }

    /// <summary>
    /// The cards depend on five calls to the server. What the last visit found is kept on the
    /// device and shown at once, like My space, so the page does not open on a spinner; the
    /// calls then run together and correct it.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        HubEvents.CardPagesUpdated += OnCardPagesUpdated;
        _hubActive = IsHubActive();
        FeedHub.Changed += OnFeedHubChanged;
        _userId = await DeviceSnapshotUser.ReadAsync(DeviceStorage, AuthenticationState);
        if (ReadSnapshot(_userId) is { } snapshot)
        {
            _libraryGroups = snapshot.LibraryGroups;
            _titleCounts = snapshot.TitleCounts ?? [];
            _showSocialDirectory = snapshot.ShowSocialDirectory;
            _canDiscover = snapshot.CanDiscover;
            _discoveryCard = snapshot.DiscoveryCard;
            _layout = snapshot.Layout ?? new CardPageLayoutDto();
            _generalPreferences = snapshot.GeneralPreferences ?? new GeneralPreferencesDto();
            _loading = false;
        }

        await LoadAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_loadedGroupId == LibraryGroupId)
            return;

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        // A refresh over cards already shown keeps them: no spinner in between.
        _loading = _libraryGroups.Count == 0 && !_canDiscover && !_showSocialDirectory;

        await Task.WhenAll(
            LoadLibraryGroupsAsync(),
            LoadSocialDirectoryAsync(),
            LoadCanDiscoverAsync(),
            LoadLayoutAsync(),
            LoadGeneralPreferencesAsync());

        _activeGroup = LibraryGroupId.HasValue
            ? _libraryGroups.FirstOrDefault(g => g.Id == LibraryGroupId.Value)
            : null;
        _loadedGroupId = LibraryGroupId;
        _loading = false;
        PersistSnapshot();
        if (LibraryGroupId is not null)
            return;

        // The cards do not wait for their counts.
        StateHasChanged();
        await LoadTitleCountsAsync();
        PersistSnapshot();
    }

    /// <summary>The titles this account sees in each library that has no text of its own.</summary>
    private async Task LoadTitleCountsAsync()
    {
        var counts = await Task.WhenAll(_libraryGroups
            .Where(group => string.IsNullOrWhiteSpace(group.Description))
            .Select(async group => (group.Id, Count: await CountTitlesAsync(group))));
        _titleCounts = counts.Where(entry => entry.Count is not null).ToDictionary(entry => entry.Id, entry => entry.Count!.Value);
    }

    private async Task<int?> CountTitlesAsync(LibraryGroupDto group)
    {
        try
        {
            var page = await MediaService.GetLiteMediasAsync(new GetMediasWithPaginationQuery
            {
                LibraryGroupIds = [group.Id],
                MediaTypes = [group.MediaType switch
                {
                    LibraryMediaType.Serie => MediaType.Serie,
                    LibraryMediaType.Music => MediaType.MusicAlbum,
                    _ => MediaType.Movie
                }],
                PageNumber = 1,
                PageSize = 1
            });
            return page?.TotalCount;
        }
        catch
        {
            return _titleCounts.TryGetValue(group.Id, out var known) ? known : null;
        }
    }

    private string Describe(LibraryGroupDto group)
    {
        if (!string.IsNullOrWhiteSpace(group.Description))
            return group.Description;

        if (!_titleCounts.TryGetValue(group.Id, out var count) || count == 0)
            return "";

        var key = group.MediaType switch
        {
            LibraryMediaType.Serie => "SeriesCount",
            LibraryMediaType.Music => "AlbumsCount",
            _ => "MoviesCount"
        };
        return count == 1 ? L[$"{key}One"] : string.Format(L[key], count.ToString("N0"));
    }

    private static bool IsCover(CardPageEntryDto entry) =>
        entry.Item is null && (CardPageCatalog.Find(entry.Card)?.IsCover ?? true);

    private static object CardKey(CardPageEntryDto entry) => entry.Item?.Id ?? (object)entry.Card!;

    // A call that fails keeps what the device remembered: a card does not vanish offline.
    private async Task LoadLibraryGroupsAsync()
    {
        try
        {
            _libraryGroups = await LibraryService.GetLibraryGroupsAsync();
        }
        catch
        {
        }
    }

    private async Task LoadSocialDirectoryAsync()
    {
        try
        {
            var discovery = await SocialUserService.GetSocialDiscoveryStateAsync();
            _showSocialDirectory = discovery.ShowDirectory;
        }
        catch
        {
        }
    }

    // Discover is off by default and given per account: no card for an account that may not use it.
    private async Task LoadCanDiscoverAsync()
    {
        try
        {
            _canDiscover = (await DiscoveryService.GetDiscoveryAvailabilityAsync()).DiscoverEnabled;
            if (_canDiscover)
                _discoveryCard = await DiscoveryService.GetDiscoveryCardAsync();
        }
        catch
        {
        }
    }

    private async Task LoadLayoutAsync()
    {
        try
        {
            _layout = await UserPreferencesService.GetCardPageLayoutAsync(CardPage.Explore) ?? _layout;
        }
        catch
        {
        }
    }

    private async Task LoadGeneralPreferencesAsync()
    {
        try
        {
            _generalPreferences = await UserPreferencesService.GetEffectiveGeneralPreferencesAsync();
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        HubEvents.CardPagesUpdated -= OnCardPagesUpdated;
        FeedHub.Changed -= OnFeedHubChanged;
    }

    private bool IsHubActive() => FeedHub.IsHubRouteActive && FeedHub.ActiveKey == FeedHubKey.Explore;

    // Kept mounted while another page is open (FeedHubPageHost): the cards show at once when it
    // comes back, and what changed on the server in between corrects them.
    private void OnFeedHubChanged()
    {
        var active = IsHubActive();
        var becameActive = active && !_hubActive;
        _hubActive = active;
        if (becameActive)
            InvokeAsync(RefreshAsync).FireAndForget();
    }

    private async Task RefreshAsync()
    {
        // Another account of this device has cards of its own.
        var userId = await DeviceSnapshotUser.ReadAsync(DeviceStorage, AuthenticationState);
        if (!string.Equals(userId, _userId, StringComparison.Ordinal))
        {
            _userId = userId;
            _libraryGroups = [];
            _titleCounts = [];
            _showSocialDirectory = false;
            _canDiscover = false;
            _discoveryCard = null;
            _layout = new CardPageLayoutDto();
            _loading = true;
            StateHasChanged();
        }

        await LoadAsync();
        StateHasChanged();
    }

    private void OnCardPagesUpdated() => InvokeAsync(async () =>
    {
        await Task.WhenAll(LoadLayoutAsync(), LoadGeneralPreferencesAsync());
        PersistSnapshot();
        StateHasChanged();
    }).FireAndForget();

    private Snapshot? ReadSnapshot(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
            return null;

        try
        {
            var json = DeviceStorage.Get(PreferenceKeys.EXPLORE_CACHE);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            // What another account of this device was shown says nothing about this one.
            var snapshot = JsonSerializer.Deserialize(json, UiApiJsonContext.Default.Snapshot);
            return string.Equals(snapshot?.UserId, userId, StringComparison.Ordinal) ? snapshot : null;
        }
        catch
        {
            return null;
        }
    }

    private void PersistSnapshot()
    {
        if (string.IsNullOrEmpty(_userId))
            return;

        try
        {
            DeviceStorage.Set(PreferenceKeys.EXPLORE_CACHE, JsonSerializer.Serialize(new Snapshot
            {
                UserId = _userId,
                LibraryGroups = _libraryGroups,
                TitleCounts = _titleCounts,
                ShowSocialDirectory = _showSocialDirectory,
                CanDiscover = _canDiscover,
                DiscoveryCard = _discoveryCard,
                Layout = _layout,
                GeneralPreferences = _generalPreferences
            }, UiApiJsonContext.Default.Snapshot));
        }
        catch
        {
            // A full or private-mode storage must not break the page: it only loses the head start.
        }
    }

    private LibraryGroupDto? FindGroup(string? card) =>
        CardPageCards.TryGetGroup(card, out var groupId) ? _libraryGroups.FirstOrDefault(group => group.Id == groupId) : null;

    private void OnCategoryClick(Guid groupId)
    {
        var group = _libraryGroups.FirstOrDefault(item => item.Id == groupId);
        var action = ExploreNavigationHelper.ResolveTapAction(
            groupId,
            group?.ExploreTapAction ?? ExploreTapAction.Suggestions,
            _generalPreferences);
        NavigateToGroup(groupId, action);
    }

    private void NavigateToGroup(Guid groupId, ExploreTapAction action) =>
        NavigationManager.NavigateTo(ExploreNavigationHelper.GetCategoryHref(groupId, action));

    internal sealed class Snapshot
    {
        public string UserId { get; set; } = "";
        public List<LibraryGroupDto> LibraryGroups { get; set; } = [];
        public Dictionary<Guid, int>? TitleCounts { get; set; }
        public bool ShowSocialDirectory { get; set; }
        public bool CanDiscover { get; set; }
        public DiscoveryCardDto? DiscoveryCard { get; set; }
        public CardPageLayoutDto? Layout { get; set; }
        public GeneralPreferencesDto? GeneralPreferences { get; set; }
    }
}
