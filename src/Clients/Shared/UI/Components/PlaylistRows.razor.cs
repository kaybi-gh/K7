using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class PlaylistRows
{
    [Parameter, EditorRequired] public List<PlaylistRowViewModel> Items { get; set; } = [];

    /// <summary>Shows where a video was left, and whether it was watched. Never on a track: it is played again and again.</summary>
    [Parameter] public bool ProgressEnabled { get; set; }

    [Parameter] public bool WatchStateMenuEnabled { get; set; }

    [Parameter] public EventCallback<PlaylistRowViewModel> OnActivated { get; set; }

    /// <summary>Without it the lines cannot be removed: the rules of a dynamic playlist choose them.</summary>
    [Parameter] public EventCallback<PlaylistRowViewModel> OnRemove { get; set; }

    // A playlist holds one type of media: every line has the same height, which the styles of
    // the lines take from here.
    private int RowHeight => Items.Count > 0 && !Items[0].IsMusic ? 84 : 64;

    private string? SubtitleOf(PlaylistRowViewModel item)
    {
        string?[] parts = item.MediaType switch
        {
            MediaType.MusicTrack => [item.ArtistName, item.AlbumTitle],
            MediaType.SerieEpisode =>
            [
                item.SerieTitle,
                item is { SeasonNumber: { } season, EpisodeNumber: { } episode } ? $"S{season} E{episode}" : null
            ],
            _ => [item.ReleaseYear?.ToString()]
        };
        var text = string.Join(", ", parts.Where(part => !string.IsNullOrEmpty(part)));
        if (item.IsUnavailable)
            text = text.Length > 0 ? $"{text}, {S["Unavailable"]}" : S["Unavailable"];

        return text.Length > 0 ? text : null;
    }

    private static MediaCardViewModel CardOf(PlaylistRowViewModel item) => new()
    {
        Id = item.MediaId.ToString(),
        Kind = item.MediaType is MediaType.SerieEpisode ? MediaCardKind.Episode : MediaCardKind.Poster,
        MediaType = item.MediaType,
        Title = item.Title,
        PictureUrl = item.CoverUrl,
        UserRating = item.UserRating,
        Watched = item.Watched,
        Progress = item.Progress
    };

    private void OnWatchStateChanged(PlaylistRowViewModel item, MediaCardViewModel? card)
    {
        if (card is null)
            return;

        item.Watched = card.Watched;
        item.Progress = card.Progress;
    }
}
