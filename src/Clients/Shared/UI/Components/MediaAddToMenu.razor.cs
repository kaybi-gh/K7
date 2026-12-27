using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Collections;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// "Add to" line of a media menu: the wish lists of the account, ticked in place, then a playlist
/// and a collection, which open their picker.
/// </summary>
public partial class MediaAddToMenu
{
    private IReadOnlyList<MediaWishListDto> _wishes = [];
    private bool _canOrganize;
    private bool _busy;
    private Guid _loadedFor;

    [Inject] private ICollectionService Collections { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    [Parameter, EditorRequired] public MediaType? MediaType { get; set; }

    /// <summary>Adds a track to the play queue. No entry without it.</summary>
    [Parameter] public EventCallback OnAddToQueue { get; set; }

    private bool ShowPlaylist => _canOrganize && MediaCardMenuActions.SupportsPlaylist(MediaType);

    // The menu of a track in a list goes to the queue and the playlists.
    private bool ShowCollections =>
        _canOrganize
        && !OnAddToQueue.HasDelegate
        && MediaCardMenuActions.SupportsCollection(MediaType);

    protected override async Task OnParametersSetAsync()
    {
        if (MediaId == Guid.Empty || MediaId == _loadedFor)
            return;

        _loadedFor = MediaId;
        _wishes = [];
        _canOrganize = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
        if (ShowCollections)
            await LoadWishesAsync();
    }

    private async Task LoadWishesAsync()
    {
        try
        {
            _wishes = await Collections.GetMediaWishListsAsync(MediaId) ?? [];
        }
        catch (HttpRequestException)
        {
            // Without their state the entries would say the wrong thing: they stay away.
            _wishes = [];
        }
    }

    private async Task ToggleWishAsync(MediaWishListDto wish)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            if (wish.Id is not { } listId)
            {
                // The account has no wish list yet: the server makes the default one.
                await Collections.AddMediaWishAsync(MediaId);
                await LoadWishesAsync();
                return;
            }

            Guid? itemId = null;
            if (wish.ItemId is { } current)
                await Collections.RemoveCollectionItemAsync(listId, current);
            else
                itemId = await Collections.AddCollectionItemAsync(listId, MediaId);

            _wishes = [.. _wishes.Select(w => w.Id == listId ? w with { ItemId = itemId } : w)];
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task AddToPlaylistAsync()
    {
        var parameters = new K7DialogParameters<AddToPlaylistDialog>
        {
            { x => x.MediaId, MediaId },
            { x => x.SourceMediaType, MediaType }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AddToPlaylistDialog>(L["AddToPlaylistTitle"], parameters, options);
    }

    private async Task AddToCollectionAsync()
    {
        var parameters = new K7DialogParameters<AddToCollectionDialog>
        {
            { x => x.MediaId, MediaId },
            { x => x.MediaType, MediaType }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AddToCollectionDialog>(L["AddToCollectionTitle"], parameters, options);
    }
}
