using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// A line of the request lists (the page "My requests" and the queue of the administrators):
/// the poster or the icon of the kind of media, the title, a subtitle and chips.
/// </summary>
public partial class RequestListRow
{
    [Parameter] public string? Id { get; set; }

    [Parameter, EditorRequired] public string Title { get; set; } = "";

    [Parameter] public string? Subtitle { get; set; }

    [Parameter] public string Href { get; set; } = "";

    [Parameter] public bool Active { get; set; }

    [Parameter] public MediaType MediaType { get; set; }

    [Parameter] public string? PosterUrl { get; set; }

    /// <summary>The chips at the end of the line.</summary>
    [Parameter] public RenderFragment? Trailing { get; set; }

    /// <summary>The icon of a kind of media, for a line without a poster.</summary>
    public static string TypeIcon(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie or MediaType.SerieSeason or MediaType.SerieEpisode => Phosphor.Television,
        MediaType.MusicAlbum => Phosphor.VinylRecord,
        MediaType.MusicArtist => Phosphor.MicrophoneStage,
        MediaType.MusicTrack => Phosphor.MusicNote,
        _ => Phosphor.FilmSlate
    };
}
