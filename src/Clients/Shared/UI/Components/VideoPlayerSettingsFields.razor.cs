using K7.Shared.Dtos;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Rows of one group of the video player settings (<see cref="VideoSettingsSections"/>), shared by the
/// personal settings page and the admin defaults. Edits <see cref="Settings"/> in place and
/// raises <see cref="Changed"/> after each change.
/// </summary>
public partial class VideoPlayerSettingsFields
{
    private static readonly int[] InactivityPromptChoices = [2, 3, 4, 5];

    private static readonly PlaybackQualityPreference[] EncodeRungs =
    [
        PlaybackQualityPreference.P4320,
        PlaybackQualityPreference.P2160,
        PlaybackQualityPreference.P1440,
        PlaybackQualityPreference.P1080,
        PlaybackQualityPreference.P720,
        PlaybackQualityPreference.P480,
        PlaybackQualityPreference.P360,
        PlaybackQualityPreference.P240,
        PlaybackQualityPreference.P144
    ];

    [Parameter, EditorRequired] public VideoPlayerSettingsDto? Settings { get; set; }
    [Parameter] public EventCallback Changed { get; set; }

    /// <summary>Group to render: seekbar, skip, next-episode, trailers, quality or subtitles.</summary>
    [Parameter, EditorRequired] public string Section { get; set; } = "";

    /// <summary>Localizer of the hosting page (personal and admin pages keep their own wording).</summary>
    [Parameter, EditorRequired] public IStringLocalizer Localizer { get; set; } = default!;

    /// <summary>True on the admin page: hints describe the server default instead of the user's choice.</summary>
    [Parameter] public bool ServerDefaults { get; set; }

    /// <summary>
    /// When false, encode rungs stay out of the lists. A saved rung still shows so the
    /// select does not go blank. Playback ignores it without the transcode right.
    /// </summary>
    [Parameter] public bool AllowTranscodedQualities { get; set; } = true;

    private string ThumbnailsHint =>
        Localizer[ServerDefaults ? "ShowSeekbarThumbnailsHintLibrary" : "ShowSeekbarThumbnailsHint"];

    private string ChapterTicksHint =>
        Localizer[ServerDefaults ? "ShowChapterTicksHintLibrary" : "ShowChapterTicksHint"];

    private IReadOnlyList<ButtonGroupOption<IntroSkipBehavior>> SkipBehaviorOptions =>
    [
        new(IntroSkipBehavior.ShowButton, Localizer["ShowButton"]),
        new(IntroSkipBehavior.AutoSkip, Localizer["AutoSkip"]),
        new(IntroSkipBehavior.Disabled, Localizer["Disabled"])
    ];

    private IReadOnlyList<ButtonGroupOption<NextEpisodeBehavior>> NextEpisodeBehaviorOptions =>
    [
        new(NextEpisodeBehavior.PlayAfterCountdown, Localizer["NextEpisodePlayAfterCountdown"]),
        new(NextEpisodeBehavior.WaitForChoice, Localizer["NextEpisodeWaitForChoice"]),
        new(NextEpisodeBehavior.ClosePlayer, Localizer["NextEpisodeClosePlayer"])
    ];

    private IReadOnlyList<ButtonGroupOption<NextEpisodeOfferTiming>> NextEpisodeOfferTimingOptions =>
    [
        new(NextEpisodeOfferTiming.EndOfEpisode, Localizer["NextEpisodeOfferAtEnd"]),
        new(NextEpisodeOfferTiming.DuringCredits, Localizer["NextEpisodeOfferDuringCredits"])
    ];

    /// <summary>Only a countdown can skip a scene after the credits without anyone asking for it.</summary>
    private string OfferTimingHint =>
        Localizer[Settings?.NextEpisodeBehavior == NextEpisodeBehavior.PlayAfterCountdown
            ? "NextEpisodeOfferTimingCountdownHint"
            : "NextEpisodeOfferTimingHint"];

    private IReadOnlyList<ButtonGroupOption<SubtitleFontSize>> SubtitleSizeOptions =>
    [
        new(SubtitleFontSize.Small, Localizer["Small"]),
        new(SubtitleFontSize.Medium, Localizer["Medium"]),
        new(SubtitleFontSize.Large, Localizer["Large"])
    ];

    private Task NotifyChangedAsync() => Changed.InvokeAsync();

    private IReadOnlyList<PlaybackQualityPreference> ChoicesFor(PlaybackQualityPreference current)
    {
        var choices = new List<PlaybackQualityPreference>
        {
            PlaybackQualityPreference.Auto,
            PlaybackQualityPreference.Original
        };

        if (AllowTranscodedQualities)
        {
            choices.AddRange(EncodeRungs);
            return choices;
        }

        if (current is not PlaybackQualityPreference.Auto
            and not PlaybackQualityPreference.Original
            && Enum.IsDefined(current))
        {
            choices.Add(current);
        }

        return choices;
    }

    private string QualityLabel(PlaybackQualityPreference value) => value switch
    {
        PlaybackQualityPreference.Auto => Localizer["QualityAuto"],
        PlaybackQualityPreference.Original => Localizer["QualityOriginal"],
        _ => $"{(int)value}p"
    };

    private Task OnNetworkQualityChanged(PlaybackQualityPreference value)
    {
        if (Settings is null)
            return Task.CompletedTask;

        Settings.NetworkQuality = value;
        return NotifyChangedAsync();
    }

    private Task OnCellularQualityChanged(PlaybackQualityPreference value)
    {
        if (Settings is null)
            return Task.CompletedTask;

        Settings.CellularQuality = value;
        return NotifyChangedAsync();
    }

    private static string FormatOpacity(double value) => $"{value:P0}";

    private static string FormatBlur(double value) => $"{value:F1} px";

    private static string FormatSkipSeconds(int value) => $"{value}s";
}
