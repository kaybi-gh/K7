using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class TableMediaThumb
{
    [Parameter] public string? ImageUrl { get; set; }
    [Parameter] public string? MediaType { get; set; }
    [Parameter] public TableMediaThumbHelper.Size Size { get; set; } = TableMediaThumbHelper.Size.Standard;

    /// <summary>The picture is a backdrop, whatever the type of the media.</summary>
    [Parameter] public bool Wide { get; set; }

    private bool IsWide =>
        Wide || TableMediaThumbHelper.ParseMediaType(MediaType) is K7.Server.Domain.Enums.MediaType.SerieEpisode;

    private string ThumbStyle =>
        TableMediaThumbHelper.BuildStyle(TableMediaThumbHelper.ParseMediaType(MediaType), Size, Wide);

    private string PlaceholderIcon
    {
        get
        {
            var mediaType = TableMediaThumbHelper.ParseMediaType(MediaType);
            return mediaType is K7.Server.Domain.Enums.MediaType.SerieEpisode
                or K7.Server.Domain.Enums.MediaType.SerieSeason
                or K7.Server.Domain.Enums.MediaType.Serie
                or K7.Server.Domain.Enums.MediaType.Movie
                ? Phosphor.FilmSlate
                : Phosphor.Image;
        }
    }
}
