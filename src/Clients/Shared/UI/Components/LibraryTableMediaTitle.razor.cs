using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class LibraryTableMediaTitle
{
    [Parameter] public string? ImageUrl { get; set; }

    /// <summary>Backdrop shown in place of the poster, when the media has one.</summary>
    [Parameter] public string? WideImageUrl { get; set; }
    [Parameter] public string? MediaType { get; set; }
    [Parameter] public string? Title { get; set; }

    /// <summary>Second line: artist, serie or year.</summary>
    [Parameter] public string? Subtitle { get; set; }

    /// <summary>Page of what the media belongs to (album, serie), opened by the picture.</summary>
    [Parameter] public MediaCardRelatedLink? Parent { get; set; }

    /// <summary>Page of what the second line names (artist, season).</summary>
    [Parameter] public string? SubtitleHref { get; set; }

    /// <summary>Same width for every picture: the titles line up when covers and backdrops are mixed.</summary>
    [Parameter] public bool AlignThumbs { get; set; }
    [Parameter] public string? Href { get; set; }
    [Parameter] public bool StopPropagation { get; set; }
    [Parameter] public string LinkClass { get; set; } = "text-sm";
    [Parameter] public string TextClass { get; set; } = "text-sm";
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public TableMediaThumbHelper.Size ThumbSize { get; set; } = TableMediaThumbHelper.Size.Standard;
}
