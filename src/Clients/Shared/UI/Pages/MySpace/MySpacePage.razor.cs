using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.Shared.UI.Pages.MySpace;

public partial class MySpacePage : IDisposable
{
    [Inject] private IPlaylistService PlaylistService { get; set; } = default!;
    [Inject] private ICollectionService CollectionService { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IMediaSharingAccess SharingAccess { get; set; } = default!;
    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private ICardPagesHubEvents HubEvents { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorage { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthenticationState { get; set; } = default!;

    private string? _userId;
    private int _playlistCount;
    private int _collectionCount;
    private bool _canRate;
    private bool _hasMusicLibrary;
    private bool _canShare;
    private bool _hasRetrospective;

    /// <summary>Null until it is known: hidden cards must not flash.</summary>
    private CardPageLayoutDto? _layout;

    private string PlaylistDescription =>
        _playlistCount > 0 ? string.Format(L["PlaylistsCount"], _playlistCount) : L["PlaylistsDesc"];

    private string CollectionsDescription =>
        _collectionCount > 0 ? string.Format(L["CollectionsCount"], _collectionCount) : L["CollectionsDesc"];

    private bool IsNativeClient => DeviceService.GetClientType() != ClientType.Web;

    private List<CardPageEntryDto> Cards =>
    [
        .. CardPageCards.Arrange(_layout, CardPageCards.MySpace.Where(IsAvailable))
            .Where(entry => !entry.Hidden && (entry.Item is null || CustomNavRoutes.IsItemAvailableForClient(entry.Item, IsNativeClient)))
    ];

    private bool IsAvailable(string card) => card switch
    {
        CardPageCards.Retrospective => _hasRetrospective,
        CardPageCards.HitParade => _hasMusicLibrary,
        CardPageCards.Reviews => _canRate,
        CardPageCards.Shares => _canShare,
        CardPageCards.Downloads => IsNativeClient,
        _ => true
    };

    private string Describe(CardPageCard card) => card.Key switch
    {
        CardPageCards.Playlists => PlaylistDescription,
        CardPageCards.Collections => CollectionsDescription,
        _ => L[card.DescriptionKey]
    };

    /// <summary>
    /// The optional entries and the counts depend on calls to the server. What the last visit
    /// found is kept on the device and shown at once, so the cards do not pop in one by one;
    /// the calls then run as before and correct it.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        HubEvents.CardPagesUpdated += OnCardPagesUpdated;
        var userId = _userId = await DeviceSnapshotUser.ReadAsync(DeviceStorage, AuthenticationState);
        ApplySnapshot(ReadSnapshot(userId));

        // Each answer is remembered as it comes: one call that hangs, or a visit that ends
        // before the slowest answered, must not lose what the others found.
        await Task.WhenAll(
            RememberAsync(LoadLayoutAsync(), userId),
            RememberAsync(LoadCanRateAsync(), userId),
            RememberAsync(LoadPlaylistsCountAsync(), userId),
            RememberAsync(LoadCollectionsCountAsync(), userId),
            RememberAsync(LoadHasMusicLibraryAsync(), userId),
            RememberAsync(LoadCanShareAsync(), userId),
            RememberAsync(LoadHasRetrospectiveAsync(), userId));
    }

    public void Dispose() => HubEvents.CardPagesUpdated -= OnCardPagesUpdated;

    private void OnCardPagesUpdated() =>
        InvokeAsync(() => RememberAsync(LoadLayoutAsync(), _userId)).FireAndForget();

    private async Task RememberAsync(Task load, string? userId)
    {
        await load;
        PersistSnapshot(userId);
    }

    private async Task LoadLayoutAsync()
    {
        try
        {
            _layout = await PreferencesService.GetCardPageLayoutAsync(CardPage.MySpace) ?? _layout;
        }
        catch
        {
        }

        _layout ??= new CardPageLayoutDto();
        StateHasChanged();
    }

    // A call that fails keeps what the device remembered: an entry does not vanish offline.
    private async Task LoadCanRateAsync()
    {
        try
        {
            _canRate = await FeatureAccess.HasCapabilityAsync(Capability.CanRate);
        }
        catch
        {
        }
    }

    // No entry while the server switch is off or the user may not see stats.
    private async Task LoadHasRetrospectiveAsync()
    {
        try
        {
            _hasRetrospective = (await RetrospectiveService.GetRetrospectiveAvailabilityAsync()).Enabled;
        }
        catch
        {
        }
    }

    // No entry while the server switch is off: no link opens and none can be created.
    // The page itself stays reachable by its address.
    private async Task LoadCanShareAsync()
    {
        try
        {
            var sharing = await SharingAccess.GetAsync();

            // An answer that stands in for a failed call is not remembered as "off".
            if (!SharingAccess.LastFetchFailed)
                _canShare = sharing is { Enabled: true, CanShare: true };
        }
        catch
        {
        }
    }

    private async Task LoadHasMusicLibraryAsync()
    {
        try
        {
            var libraries = await LibraryService.GetLibrariesAsync();
            _hasMusicLibrary = libraries.Any(l => l.MediaType == LibraryMediaType.Music);
        }
        catch
        {
        }
    }

    private async Task LoadPlaylistsCountAsync()
    {
        try
        {
            var result = await PlaylistService.GetPlaylistsAsync(pageSize: 1);
            _playlistCount = result?.TotalCount ?? result?.Items?.Count ?? 0;
        }
        catch
        {
        }
    }

    private async Task LoadCollectionsCountAsync()
    {
        try
        {
            var result = await CollectionService.GetCollectionsAsync(pageSize: 1);
            _collectionCount = result?.TotalCount ?? result?.Items?.Count ?? 0;
        }
        catch
        {
        }
    }

    private Snapshot? ReadSnapshot(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
            return null;

        try
        {
            var json = DeviceStorage.Get(PreferenceKeys.MY_SPACE_CACHE);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            // What another account of this device was shown says nothing about this one.
            var snapshot = JsonSerializer.Deserialize(json, UiJsonContext.Default.Snapshot);
            return string.Equals(snapshot?.UserId, userId, StringComparison.Ordinal) ? snapshot : null;
        }
        catch
        {
            return null;
        }
    }

    private void ApplySnapshot(Snapshot? snapshot)
    {
        if (snapshot is null)
            return;

        _layout = snapshot.Layout ?? new CardPageLayoutDto();
        _playlistCount = snapshot.PlaylistCount;
        _collectionCount = snapshot.CollectionCount;
        _canRate = snapshot.CanRate;
        _hasMusicLibrary = snapshot.HasMusicLibrary;
        _canShare = snapshot.CanShare;
        _hasRetrospective = snapshot.HasRetrospective;
    }

    private void PersistSnapshot(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
            return;

        try
        {
            DeviceStorage.Set(PreferenceKeys.MY_SPACE_CACHE, JsonSerializer.Serialize(new Snapshot
            {
                UserId = userId,
                Layout = _layout,
                PlaylistCount = _playlistCount,
                CollectionCount = _collectionCount,
                CanRate = _canRate,
                HasMusicLibrary = _hasMusicLibrary,
                CanShare = _canShare,
                HasRetrospective = _hasRetrospective
            }, UiJsonContext.Default.Snapshot));
        }
        catch
        {
            // A full or private-mode storage must not break the page: it only loses the head start.
        }
    }

    internal sealed class Snapshot
    {
        public string UserId { get; set; } = "";
        public CardPageLayoutDto? Layout { get; set; }
        public int PlaylistCount { get; set; }
        public int CollectionCount { get; set; }
        public bool CanRate { get; set; }
        public bool HasMusicLibrary { get; set; }
        public bool CanShare { get; set; }
        public bool HasRetrospective { get; set; }
    }
}
