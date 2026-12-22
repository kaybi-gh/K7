using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Shell of the admin video playback settings: one index shared by the page of the defaults of the
/// accounts and the page of the transcoding of the server, which saves on its own.
/// </summary>
public partial class AdminVideoPlaybackSplit
{
    public const string BasePath = "/admin/video-playback";

    private static readonly string[] _defaultsSections =
    [
        VideoSettingsSections.Tracks,
        VideoSettingsSections.Quality,
        VideoSettingsSections.Seekbar,
        VideoSettingsSections.Skip,
        VideoSettingsSections.NextEpisode,
        VideoSettingsSections.Trailers,
        VideoSettingsSections.Subtitles,
        VideoSettingsSections.Resume
    ];

    /// <summary>One of <see cref="VideoSettingsSections"/>: the sub-page on screen.</summary>
    [Parameter, EditorRequired] public string Section { get; set; } = VideoSettingsSections.Tracks;

    /// <summary>False on the bare index address, which shows the index alone on narrow screens and TV.</summary>
    [Parameter] public bool DetailOpen { get; set; } = true;

    [Parameter] public RenderFragment? ChildContent { get; set; }

    private IReadOnlyList<SettingsSection> Sections =>
    [
        new(VideoSettingsSections.Tracks, Phosphor.Translate, Lt["SectionTitle"], Ls["TracksSectionDescription"]),
        new(VideoSettingsSections.Quality, Phosphor.Sliders, L["QualitySection"], Ls["QualitySectionDescription"]),
        new(VideoSettingsSections.Seekbar, Phosphor.FastForward, L["SeekbarSection"], Ls["SeekbarSectionDescription"]),
        new(VideoSettingsSections.Skip, Phosphor.SkipForward, L["IntroSkipSection"], Ls["IntroSkipSectionDescription"]),
        new(VideoSettingsSections.NextEpisode, Phosphor.Queue, L["NextEpisodeSection"], Ls["NextEpisodeSectionDescription"]),
        new(VideoSettingsSections.Trailers, Phosphor.FilmStrip, L["TrailersSection"], Ls["TrailersSectionDescription"]),
        new(VideoSettingsSections.Subtitles, Phosphor.ClosedCaptioning, L["SubtitleSection"], Ls["SubtitleSectionDescription"]),
        new(VideoSettingsSections.Resume, Phosphor.ClockCounterClockwise, Ls["ResumeSectionTitle"], Ls["ResumeSectionDescription"]),
        new(VideoSettingsSections.Transcoding, Phosphor.Cpu, L["TranscodingSection"], L["TranscodingSectionDescription"])
    ];

    /// <summary>True for a sub-page that edits the defaults of the accounts.</summary>
    public static bool IsDefaultsSection(string? section) => _defaultsSections.Contains(section);
}
