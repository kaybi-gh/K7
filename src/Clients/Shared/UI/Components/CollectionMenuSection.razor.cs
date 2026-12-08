using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The collection entries of the menu of a media page: one click for the default wish
/// collection, and the picker of every collection, standard or wishes.
/// </summary>
public partial class CollectionMenuSection
{
    private bool _canCollect;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    /// <summary>Type of the media: the picker offers the collections that take it.</summary>
    [Parameter] public MediaType? MediaType { get; set; }

    protected override async Task OnInitializedAsync() =>
        _canCollect = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);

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
