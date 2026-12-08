using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

public partial class ExternalTitleCard
{
    private MediaCardViewModel _model = default!;
    private RenderFragment _menu = default!;
    private string _href = "";
    private string? _placeholderIcon;
    private bool _isMusic;
    private bool _inWatchlist;
    private bool _watchlistBusy;
    private bool? _inWatchlistParameter;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    [Parameter, EditorRequired] public string ExternalId { get; set; } = "";

    [Parameter, EditorRequired] public string Title { get; set; } = "";

    [Parameter] public int? ReleaseYear { get; set; }

    /// <summary>Line under the title, in place of the release year.</summary>
    [Parameter] public string? Subtitle { get; set; }

    [Parameter] public string? PosterUrl { get; set; }

    /// <summary>Set when the server has the title and the account may open it: the card then leads there.</summary>
    [Parameter] public Guid? CatalogMediaId { get; set; }

    [Parameter] public bool InWatchlist { get; set; }

    [Parameter] public MediaRequestStatus? RequestStatus { get; set; }

    /// <summary>Offers to add the title to the watchlist, or to remove it, in the context menu.</summary>
    [Parameter] public bool WatchlistMenuEnabled { get; set; }

    /// <summary>Raised after the menu changed the watchlist, with the new state of the title.</summary>
    [Parameter] public EventCallback<bool> OnWatchlistChanged { get; set; }

    /// <summary>More items for the context menu, after the ones of the card.</summary>
    [Parameter] public RenderFragment? MenuContent { get; set; }

    [Parameter] public bool ContextMenuEnabled { get; set; } = true;

    /// <summary>Where every card is in the watchlist, the badge says nothing.</summary>
    [Parameter] public bool WatchlistBadgeHidden { get; set; }

    /// <summary>The card no longer leads to the page: something around it takes the click (selection).</summary>
    [Parameter] public bool LinkDisabled { get; set; }

    [Parameter] public bool Selected { get; set; }

    private bool MenuShown => ContextMenuEnabled && !LinkDisabled;

    protected override void OnInitialized() => _menu = MenuItems;

    protected override void OnParametersSet()
    {
        // The menu changes the state on its own; the parameter wins again when the parent changes it.
        if (_inWatchlistParameter != InWatchlist)
        {
            _inWatchlistParameter = InWatchlist;
            _inWatchlist = InWatchlist;
        }

        // Music shows as a square cover, with its own picture when it has none.
        _isMusic = ExternalTitleRoutes.IsMusic(MediaType);
        _placeholderIcon = MediaType switch
        {
            MediaType.MusicArtist => Phosphor.MicrophoneStage,
            MediaType.MusicAlbum => Phosphor.VinylRecord,
            _ => null
        };
        _href = ExternalTitleRoutes.Href(MediaType, ExternalId, CatalogMediaId);
        _model = new MediaCardViewModel
        {
            Id = $"{ExternalTitleRoutes.ToKind(MediaType)}-{ExternalId}",
            Title = Title,
            PictureUrl = PosterUrl,
            MediaType = MediaType,
            AdditionalInformations = Subtitle ?? ReleaseYear?.ToString()
        };
    }

    private void Open() => Navigation.NavigateTo(_href);

    private async Task ToggleWatchlistAsync()
    {
        // A second click while the first one is on its way would add then remove the title.
        if (_watchlistBusy)
            return;

        _watchlistBusy = true;
        var add = !_inWatchlist;
        try
        {
            if (add)
                await DiscoveryService.AddToWatchlistAsync(MediaType, ExternalId);
            else
                await DiscoveryService.RemoveFromWatchlistAsync(MediaType, ExternalId);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }
        finally
        {
            _watchlistBusy = false;
        }

        _inWatchlist = add;
        Snackbar.Add(add ? L["AddedToWatchlist"] : L["RemovedFromWatchlist"], K7Severity.Success);
        StateHasChanged();
        await OnWatchlistChanged.InvokeAsync(add);
    }
}
