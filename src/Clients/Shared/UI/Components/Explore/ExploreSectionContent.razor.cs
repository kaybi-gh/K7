using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Explore;

public partial class ExploreSectionContent
{
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    [Parameter] public RenderFragment ChildContent { get; set; } = default!;
    [Parameter] public bool IsTv { get; set; }
    [Parameter] public bool IsLoading { get; set; }

    /// <summary>The shape of the cards to come, for the placeholders: covers for music.</summary>
    [Parameter] public MediaCardVariant SkeletonVariant { get; set; } = MediaCardVariant.Poster;

    [Parameter] public string? GroupTitle { get; set; }
    [Parameter] public string? BrowseHref { get; set; }
    [Parameter] public string? BrowseLabel { get; set; }
    [Parameter] public string? BackAriaLabel { get; set; }
    [Parameter] public EventCallback OnBack { get; set; }

    private ExploreTvHeroPanel? _heroPanel;
    private ExploreTvFocusContext? _tvFocusContext;
    private bool _focusApplied;
    private bool _wasLoading = true;

    protected override void OnParametersSet()
    {
        if (IsLoading && !_wasLoading)
            _focusApplied = false;

        _wasLoading = IsLoading;
    }

    protected override void OnInitialized()
    {
        _tvFocusContext = new ExploreTvFocusContext
        {
            OnItemFocused = OnTvItemFocused,
            TrySetInitialItem = TrySetInitialItem,
            SetFallbackItem = item => _heroPanel?.SetFallbackItem(item),
            NotifyFirstShelfEmpty = () => _heroPanel?.NotifyFirstShelfEmpty(),
            UseDetailedFeed = true
        };
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!IsTv || IsLoading || _focusApplied)
            return;

        try
        {
            await SpatialNav.FocusFirstAsync("[data-carousel-item] a, [data-carousel-item] button");
            _focusApplied = true;
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnTvItemFocused(MediaCardViewModel item) => _heroPanel?.NotifyFocused(item);

    private void TrySetInitialItem(MediaCardViewModel item) => _heroPanel?.TrySetInitialItem(item);
}
