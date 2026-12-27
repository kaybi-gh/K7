using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>One sub-page of a <see cref="K7SettingsSplit"/>: route key, index icon, title and short description.</summary>
public sealed record SettingsSection(string Key, string Icon, string Title, string? Description = null);

/// <summary>One group of settings of a sub-page, shown in its own panel.</summary>
public sealed record SettingsGroup(string Key, string Title);

/// <summary>Sub-page keys of the video playback settings (personal page and admin defaults).</summary>
public static class VideoSettingsSections
{
    public const string Tracks = "tracks";
    public const string Subtitles = "subtitles";
    public const string Quality = "quality";
    public const string Controls = "controls";
    public const string Episodes = "episodes";
    public const string Resume = "resume";
    public const string ThemeSongs = "theme-songs";
    public const string Advanced = "advanced";

    // Groups of Controls and Episodes.
    public const string Seekbar = "seekbar";
    public const string Trailers = "trailers";
    public const string Skip = "skip";
    public const string NextEpisode = "next-episode";

    /// <summary>
    /// Index entries the account and the server share, in display order. <paramref name="localizer"/>
    /// is the video settings page localizer, <paramref name="tracksLocalizer"/> the track selection one.
    /// </summary>
    public static IReadOnlyList<SettingsSection> Build(IStringLocalizer localizer, IStringLocalizer tracksLocalizer) =>
    [
        new(Tracks, Phosphor.Translate, tracksLocalizer["SectionTitle"], localizer["TracksSectionDescription"]),
        new(Subtitles, Phosphor.ClosedCaptioning, localizer["SubtitleSection"], localizer["SubtitleSectionDescription"]),
        new(Quality, Phosphor.Sliders, localizer["QualitySection"], localizer["QualitySectionDescription"]),
        new(Controls, Phosphor.FastForward, localizer["ControlsSection"], localizer["ControlsSectionDescription"]),
        new(Episodes, Phosphor.Queue, localizer["EpisodesSection"], localizer["EpisodesSectionDescription"]),
        new(Resume, Phosphor.ClockCounterClockwise, localizer["ResumeSectionTitle"], localizer["ResumeSectionDescription"]),
        new(ThemeSongs, Phosphor.MusicNotesSimple, localizer["ThemeSongsSection"], localizer["ThemeSongsSectionDescription"])
    ];

    /// <summary>The groups of a sub-page, in display order: most have a single one, named like the sub-page.</summary>
    public static IReadOnlyList<SettingsGroup> Groups(SettingsSection section, IStringLocalizer localizer) => section.Key switch
    {
        Controls => [new(Seekbar, localizer["SeekbarSection"]), new(Trailers, localizer["TrailersSection"])],
        Episodes => [new(Skip, localizer["IntroSkipSection"]), new(NextEpisode, localizer["NextEpisodeSection"])],
        _ => [new(section.Key, section.Title)]
    };

    /// <summary>The sub-page of an address: a group that had its own sub-page leads to the one that took it.</summary>
    public static string? Resolve(string? section) => section switch
    {
        Seekbar or Trailers => Controls,
        Skip or NextEpisode => Episodes,
        _ => section
    };
}

/// <summary>Sub-page keys of the audio playback settings (personal page and admin defaults).</summary>
public static class AudioSettingsSections
{
    public const string Sound = "sound";
    public const string Playback = "playback";
    public const string Quality = "quality";

    // Groups of Sound and Playback.
    public const string Loudness = "loudness";
    public const string Equalizer = "equalizer";
    public const string Crossfade = "crossfade";
    public const string Behavior = "behavior";
    public const string Tracking = "tracking";

    /// <summary>Index entries, in display order. <paramref name="localizer"/> is the audio settings page localizer.</summary>
    public static IReadOnlyList<SettingsSection> Build(IStringLocalizer localizer) =>
    [
        new(Sound, Phosphor.Faders, localizer["SoundSection"], localizer["SoundSectionDescription"]),
        new(Playback, Phosphor.Queue, localizer["PlaybackSection"], localizer["PlaybackSectionDescription"]),
        new(Quality, Phosphor.WifiHigh, localizer["StreamingQuality"], localizer["StreamingQualitySectionDescription"])
    ];

    /// <summary>The groups of a sub-page, in display order.</summary>
    public static IReadOnlyList<SettingsGroup> Groups(SettingsSection section, IStringLocalizer localizer) => section.Key switch
    {
        Sound =>
        [
            new(Loudness, localizer["LoudnessNormalization"]),
            new(Equalizer, localizer["Equalizer"]),
            new(Crossfade, localizer["Crossfade"])
        ],
        Playback => [new(Behavior, localizer["PlayerBehavior"]), new(Tracking, localizer["TrackingSectionTitle"])],
        _ => [new(section.Key, section.Title)]
    };

    /// <summary>The sub-page of an address: a group that had its own sub-page leads to the one that took it.</summary>
    public static string? Resolve(string? section) => section switch
    {
        Loudness or Equalizer or Crossfade => Sound,
        Behavior or Tracking or "autoplay" => Playback,
        _ => section
    };
}
