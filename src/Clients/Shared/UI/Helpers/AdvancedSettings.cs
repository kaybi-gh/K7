using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>The settings each page folds in a <see cref="K7AdvancedSettings"/>.</summary>
public static class AdvancedSettings
{
    public static IReadOnlyList<string> Subtitles { get; } =
    [
        SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleBackgroundOpacity)),
        SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowEnabled)),
        SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowColor)),
        SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowBlur))
    ];

    public static IReadOnlyList<string> Resume { get; } =
    [
        SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.MinResumePercent)),
        SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.MinResumeDurationSeconds))
    ];

    public static IReadOnlyList<string> Loudness { get; } =
    [
        SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LoudnessTargetLufs)),
        SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LoudnessPreampDb)),
        SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LimiterEnabled))
    ];

    public static IReadOnlyList<string> MusicTracking { get; } =
        [SettingIds.AudioPolicy(nameof(AudioPlaybackPolicySettingsDto.CompletedMinDurationSeconds))];

    public static IReadOnlyList<string> Transcoding { get; } =
        Rows(nameof(AdminTranscodingPanel), "EnableHdrTonemap", "TranscodeTempQuotaMb", "EncoderThrottleBufferSegments");

    public static IReadOnlyList<string> MusicIntelligence { get; } =
        Rows(nameof(AdminMusicIntelligencePanel), "AutoAnalysisDelay", "FullAnalysisInterval");

    private static string[] Rows(string source, params string[] keys) => [.. keys.Select(key => $"{source}.{key}")];
}
