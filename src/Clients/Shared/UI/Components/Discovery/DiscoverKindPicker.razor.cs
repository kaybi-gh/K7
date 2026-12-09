using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// Picks one kind of title among the ones that are on: movies, series, music
/// (<see cref="MediaType.MusicAlbum"/>). Shows nothing with fewer than two kinds.
/// </summary>
public partial class DiscoverKindPicker
{
    /// <summary>The kinds offered, in order (see <see cref="Helpers.DiscoverKinds.Available"/>).</summary>
    [Parameter, EditorRequired] public IReadOnlyList<MediaType> Kinds { get; set; } = [];

    [Parameter] public MediaType Value { get; set; }

    [Parameter] public EventCallback<MediaType> ValueChanged { get; set; }

    [Parameter] public string? Class { get; set; }

    private IReadOnlyList<ButtonGroupOption<MediaType>> Options =>
        [.. Kinds.Select(kind => new ButtonGroupOption<MediaType>(kind, Label(kind)))];

    private string Label(MediaType kind) => kind switch
    {
        MediaType.Serie => L["Series"],
        MediaType.MusicAlbum or MediaType.MusicArtist => L["Music"],
        _ => L["Movies"]
    };
}
