using K7.Clients.Shared.Models;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Explore;

public partial class ExploreTopTracksTable
{
    [Parameter] public Guid[] LibraryIds { get; set; } = [];
    [Parameter] public bool IsTv { get; set; }

    private List<TopTrackViewModel> _tracks = [];
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            // More than shown: a track without a file is left out.
            var result = await MediaService.GetTopMusicTracksAsync(
                LibraryIds.Length > 0 ? LibraryIds : null,
                count: 20);

            _tracks = result
                .Select(item => TopTrackViewModel.From(item, ApiClient, S["Untitled"]))
                .OfType<TopTrackViewModel>()
                .ToList();
        }
        catch
        {
            _tracks = [];
        }

        _loading = false;
    }

    private async Task PlayTrackAsync(TopTrackViewModel track)
    {
        var queue = _tracks.Select(t => t.Track).ToList();
        await Audio.PlayTracksAsync(queue, Math.Max(0, _tracks.IndexOf(track)));
    }
}
