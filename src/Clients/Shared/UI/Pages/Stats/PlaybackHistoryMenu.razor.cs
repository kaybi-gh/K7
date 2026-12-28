using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Stats;

/// <summary>Menu of a line of the history: the media it is about, then the play itself.</summary>
public partial class PlaybackHistoryMenu
{
    private bool _canRate;
    private bool _canOrganize;
    private PlaybackHistoryItemDto? _modelOf;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;

    [Parameter, EditorRequired] public PlaybackHistoryItemDto Item { get; set; } = default!;

    /// <summary>What can be done with the play, after the actions of the media.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    private MediaCardViewModel Model { get; set; } = default!;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_modelOf, Item))
            return;

        _modelOf = Item;
        Model = new MediaCardViewModel
        {
            Id = Item.MediaId.ToString(),
            MediaType = TableMediaThumbHelper.ParseMediaType(Item.MediaType),
            Title = Item.MediaName ?? Item.MediaTitle ?? S["Untitled"],
            PictureUrl = Item.ImageUrl,
            UserRating = Item.UserRating,
            RelatedLinks = MediaCardRelatedLinks.Build(Item.SerieId, Item.SeasonNumber, Item.AlbumId, Item.ArtistId)
        };
    }

    protected override async Task OnInitializedAsync()
    {
        var capabilities = await MediaCardMenuCapabilities.GetAsync(FeatureAccess);
        _canRate = capabilities.CanRate;
        _canOrganize = capabilities.CanCreateLibrary;
    }
}
