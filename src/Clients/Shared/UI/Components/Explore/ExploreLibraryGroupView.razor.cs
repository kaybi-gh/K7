using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Explore;

public partial class ExploreLibraryGroupView : IDisposable
{
    [Inject] private IExploreGroupStore ExploreGroupStore { get; set; } = default!;
    [Inject] private IHomeFeedStore HomeFeedStore { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;

    [Parameter, EditorRequired] public LibraryGroupDto Group { get; set; } = default!;
    [Parameter] public bool IsTv { get; set; }

    private List<MediaTagValueDto> _genres = [];
    private Guid[] _libraryGroupIds = [];
    private Guid[] _libraryIds = [];
    private bool _loading = true;
    private bool _showSeeAll;
    private Guid _loadedGroupId;

    private string BrowseHref => $"/library-groups/{Group.Id}";

    private static readonly HashSet<MediaType> _movieTypes = [MediaType.Movie];
    private static readonly HashSet<MediaType> _serieTypes = [MediaType.Serie];
    private static readonly HashSet<MediaType> _musicAlbumTypes = [MediaType.MusicAlbum];

    private static readonly HashSet<MediaOrderingOption> CreatedOrder = [MediaOrderingOption.CreatedDesc];
    private static readonly HashSet<MediaOrderingOption> TrendingOrder = [MediaOrderingOption.TrendingDesc];
    private static readonly HashSet<MediaOrderingOption> ProviderRatingOrder = [MediaOrderingOption.ProviderRatingDesc];

    protected override void OnInitialized()
    {
        ExploreGroupStore.Changed += OnExploreGroupChanged;
        HomeFeedStore.Changed += OnHomeFeedChanged;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Group.Id == _loadedGroupId)
            return;

        await LoadGroupAsync(showLoading: true);
    }

    public void Dispose()
    {
        ExploreGroupStore.Changed -= OnExploreGroupChanged;
        HomeFeedStore.Changed -= OnHomeFeedChanged;
    }

    private void OnExploreGroupChanged(Guid groupId)
    {
        if (groupId != Group.Id)
            return;

        InvokeAsync(() => LoadGroupAsync(showLoading: false)).FireAndForget();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (!_loading)
            PerfTrace.Mark("Explore", "ready");
    }

    private async Task LoadGroupAsync(bool showLoading)
    {
        if (showLoading)
            _loading = true;

        _loadedGroupId = Group.Id;
        _libraryGroupIds = [Group.Id];
        _libraryIds = Group.LibraryIds.ToArray();

        var showSeeAll = ReadShowSeeAllAsync();
        var snapshot = await ExploreGroupStore.EnsureGroupAsync(Group.Id);
        _showSeeAll = await showSeeAll;
        _genres = snapshot?.Genres.ToList() ?? [];

        _loading = false;
    }

    // The choice comes with the layout of the home, already here when the home was opened.
    private async Task<bool> ReadShowSeeAllAsync()
    {
        if (IsTv)
            return false;

        if (HomeFeedStore.IsLoaded)
            return HomeFeedStore.ShowSeeAll;

        try
        {
            return (await PreferencesService.GetHomeLayoutAsync()).ShowSeeAll;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private void OnHomeFeedChanged()
    {
        if (IsTv || !HomeFeedStore.IsLoaded || HomeFeedStore.ShowSeeAll == _showSeeAll)
            return;

        InvokeAsync(() =>
        {
            _showSeeAll = HomeFeedStore.ShowSeeAll;
            StateHasChanged();
        }).FireAndForget();
    }

    private void GoBack() => NavigationManager.NavigateTo("/explore");

    private void GoToBrowse() => NavigationManager.NavigateTo(BrowseHref);
}
