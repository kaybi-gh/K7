using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

public partial class ExternalTitleListItem
{
    [Parameter, EditorRequired] public ExternalTitleDto Title { get; set; } = default!;

    /// <summary>Buttons at the end of the line, in place of the badge.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    private bool IsMusic => ExternalTitleRoutes.IsMusic(Title.MediaType);

    private string Href => ExternalTitleRoutes.Href(Title.MediaType, Title.ExternalId, Title.CatalogMediaId);

    private string RootClass => $"library-list-item focusable {(IsMusic ? "library-list-item--square" : "library-list-item--poster")}";

    private LiteMediaThumbnailHelper.ThumbShape Shape =>
        IsMusic ? LiteMediaThumbnailHelper.ThumbShape.Square : LiteMediaThumbnailHelper.ThumbShape.Poster;

    private int ThumbWidth => LiteMediaThumbnailHelper.GetThumbSize(Shape).Width;

    private int ThumbHeight => LiteMediaThumbnailHelper.GetThumbSize(Shape).Height;

    private string PlaceholderIcon => Title.MediaType switch
    {
        MediaType.MusicArtist => Phosphor.MicrophoneStage,
        MediaType.MusicAlbum => Phosphor.VinylRecord,
        _ => Phosphor.FilmSlate
    };

    private string? SecondaryText => !string.IsNullOrWhiteSpace(Title.Subtitle)
        ? Title.Subtitle
        : Title.ReleaseYear?.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
