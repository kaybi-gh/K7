using K7.Shared.Dtos.Entities.Medias;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Players;

/// <summary>
/// Small card that offers the next episode over the credits while the video keeps playing.
/// Display only: <see cref="SkipSegmentOverlay"/> decides when it shows and counts down.
/// </summary>
public partial class NextEpisodeCreditsCard
{
    /// <summary>Also read by navigation.js: the select key presses this button.</summary>
    private const string SelectedClass = "credits-card-selected";

    [Parameter, EditorRequired] public LiteSerieEpisodeDto Episode { get; set; } = default!;
    [Parameter] public string? StillUrl { get; set; }

    /// <summary>Seconds left before the next episode starts, or null without a countdown.</summary>
    [Parameter] public int? SecondsLeft { get; set; }

    [Parameter] public int CountdownDurationSeconds { get; set; }
    [Parameter] public bool AsksStillWatching { get; set; }

    /// <summary>The player controls are on screen: the card moves above them.</summary>
    [Parameter] public bool ControlsVisible { get; set; }

    /// <summary>
    /// Button chosen with the arrows while the controls are hidden, null before the first arrow.
    /// The keyboard focus itself stays on the player.
    /// </summary>
    [Parameter] public bool? WatchCreditsSelected { get; set; }

    [Parameter] public EventCallback OnPlay { get; set; }
    [Parameter] public EventCallback OnWatchCredits { get; set; }

    private string PlayClass => WatchCreditsSelected == false ? SelectedClass : "";

    private string WatchCreditsClass => WatchCreditsSelected == true ? SelectedClass : "";

    private double ProgressPercent => CountdownDurationSeconds > 0
        ? (double)(SecondsLeft ?? 0) / CountdownDurationSeconds * 100
        : 0;
}
