using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Entities;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.Shared.UI.Pages;

public partial class ExplorePage : IDisposable
{
    [SupplyParameterFromQuery(Name = "library-group")]
    public Guid? LibraryGroupId { get; set; }

    /// <summary>Where the Discover card leads. Discover belongs to Explore.</summary>
    public const string DiscoverPath = "/discover";

    [Inject] private ISocialUserService SocialUserService { get; set; } = default!;
    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private ICardPagesHubEvents HubEvents { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthenticationState { get; set; } = default!;

    private List<LibraryGroupDto> _libraryGroups = [];
    private LibraryGroupDto? _activeGroup;
    private bool _loading = true;
    private bool _showSocialDirectory;
    private bool _canDiscover;
    private GeneralPreferencesDto _generalPreferences = new();
    private CardPageLayoutDto _layout = new();
    private Guid? _loadedGroupId;
    private string? _userId;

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
        _userId = await DeviceSnapshotUser.ReadAsync(DeviceStorage, AuthenticationState);
        if (ReadSnapshot(_userId) is { } snapshot)
        {
            _libraryGroups = snapshot.LibraryGroups;
            _showSocialDirectory = snapshot.ShowSocialDirectory;
            _canDiscover = snapshot.CanDiscover;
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
    }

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

    public void Dispose() => HubEvents.CardPagesUpdated -= OnCardPagesUpdated;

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
                ShowSocialDirectory = _showSocialDirectory,
                CanDiscover = _canDiscover,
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
        public bool ShowSocialDirectory { get; set; }
        public bool CanDiscover { get; set; }
        public CardPageLayoutDto? Layout { get; set; }
        public GeneralPreferencesDto? GeneralPreferences { get; set; }
    }
}
