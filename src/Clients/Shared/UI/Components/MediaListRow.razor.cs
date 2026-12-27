using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>The picture at the start of a <see cref="MediaListRow"/>.</summary>
public enum MediaListRowPicture
{
    None,

    /// <summary>The cover of an album.</summary>
    Square,

    /// <summary>The still of a video.</summary>
    Wide
}

/// <summary>
/// A line of a list of tracks or of videos. The stars show on the lines that have a rating and
/// on the one being pointed at: a column of empty stars says nothing.
/// </summary>
public partial class MediaListRow : IDisposable
{
    private bool _playing;
    private int? _rating;
    private int? _lastRating;
    private Guid? _lastMediaId;

    [Inject] private IAudioPlayerService Audio { get; set; } = default!;

    /// <summary>Number of the track, position or rank. It turns into a play icon on the line being pointed at, and tells what plays.</summary>
    [Parameter] public string? Lead { get; set; }

    [Parameter] public MediaListRowPicture Picture { get; set; }

    [Parameter] public string? ImageUrl { get; set; }

    /// <summary>The picture has another shape than its frame (a poster in a wide frame): shows all of it.</summary>
    [Parameter] public bool ContainPicture { get; set; }

    [Parameter, EditorRequired] public string Title { get; set; } = "";

    [Parameter] public string? Subtitle { get; set; }

    /// <summary>A second line made of links. Wins over <see cref="Subtitle"/>.</summary>
    [Parameter] public RenderFragment? SubtitleContent { get; set; }

    /// <summary>The media of the line: what is rated, and what tells that it is playing.</summary>
    [Parameter] public Guid? MediaId { get; set; }

    /// <summary>Plays outside of the music player (a preview). The player tells the rest.</summary>
    [Parameter] public bool Playing { get; set; }

    [Parameter] public bool Rateable { get; set; } = true;

    [Parameter] public int? Rating { get; set; }

    [Parameter] public string? Duration { get; set; }

    [Parameter] public bool Unavailable { get; set; }

    [Parameter] public bool Watched { get; set; }

    [Parameter] public double Progress { get; set; }

    [Parameter] public string? RowId { get; set; }

    [Parameter] public string? Class { get; set; }

    [Parameter] public RenderFragment? Actions { get; set; }

    /// <summary>Without it the line can be reached, not opened.</summary>
    [Parameter] public EventCallback OnActivated { get; set; }

    private string RootClass => string.Join(' ', new[]
    {
        OnActivated.HasDelegate && !Unavailable ? "media-list-row--active" : null,
        Picture is MediaListRowPicture.Wide ? "media-list-row--wide" : null,
        IsPlaying ? "media-list-row--playing" : null,
        Unavailable ? "media-list-row--unavailable" : null,
        Class
    }.Where(c => !string.IsNullOrEmpty(c)));

    private bool IsPlaying => _playing || Playing;

    protected override void OnInitialized() => Audio.CurrentTrackChanged += OnCurrentTrackChanged;

    public void Dispose() => Audio.CurrentTrackChanged -= OnCurrentTrackChanged;

    protected override void OnParametersSet()
    {
        _playing = Plays(Audio.CurrentTrack);
        if (MediaId == _lastMediaId && Rating == _lastRating)
            return;

        _lastMediaId = MediaId;
        _lastRating = Rating;
        _rating = Rating;
    }

    private bool Plays(AudioQueueItem? track) => MediaId is { } mediaId && track?.MediaId == mediaId;

    // Only the line that stops and the one that starts are drawn again.
    private void OnCurrentTrackChanged(AudioQueueItem? track)
    {
        var playing = Plays(track);
        if (playing == _playing)
            return;

        _playing = playing;
        InvokeAsync(StateHasChanged).FireAndForget();
    }

    private void OnRatingChanged(int? rating) => _rating = rating;
}
