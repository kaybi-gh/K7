using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Collections;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Name, page and readable value of the settings an account inherits from the server, for the
/// places that list them outside their page. Texts come from the page of the setting, so both
/// say the same. A setting that is missing here shows no line: <see cref="Unlisted"/> holds the
/// ones left out on purpose.
/// </summary>
public sealed class InheritedSettingTexts(IStringLocalizerFactory localizers)
{
    private static readonly Func<ValueContext, string> _skipBehavior =
        Keys(("ShowButton", "ShowButton"), ("AutoSkip", "AutoSkip"), ("Disabled", "Disabled"));

    private static readonly Func<ValueContext, string> _subtitles =
        Keys(("Off", "SubOff"), ("ForcedOnly", "SubForcedOnly"), ("Full", "SubFull"), ("HearingImpaired", "SubHearingImpaired"));

    private static readonly Dictionary<string, Entry> _entries = new()
    {
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleFontFamily))] = new(typeof(SettingsVideoPlayerPage), "SubtitleFontFamily", "/settings/video-playback/subtitles", FontFamily),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleFontSize))] = new(typeof(SettingsVideoPlayerPage), "SubtitleFontSize", "/settings/video-playback/subtitles", Keys(("Small", "Small"), ("Medium", "Medium"), ("Large", "Large"))),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleFontColor))] = new(typeof(SettingsVideoPlayerPage), "SubtitleFontColor", "/settings/video-playback/subtitles", Text),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleBackgroundOpacity))] = new(typeof(SettingsVideoPlayerPage), "SubtitleBackgroundOpacity", "/settings/video-playback/subtitles", Number("P0")),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowEnabled))] = new(typeof(SettingsVideoPlayerPage), "SubtitleShadow", "/settings/video-playback/subtitles", Switch),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowColor))] = new(typeof(SettingsVideoPlayerPage), "SubtitleShadowColor", "/settings/video-playback/subtitles", Text),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SubtitleShadowBlur))] = new(typeof(SettingsVideoPlayerPage), "SubtitleShadowBlur", "/settings/video-playback/subtitles", Number("0.0", " px")),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.ShowSeekbarThumbnails))] = new(typeof(SettingsVideoPlayerPage), "ShowSeekbarThumbnails", "/settings/video-playback/controls", Switch),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.ShowChapterTicks))] = new(typeof(SettingsVideoPlayerPage), "ShowChapterTicks", "/settings/video-playback/controls", Switch),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SkipBackSeconds))] = new(typeof(SettingsVideoPlayerPage), "SkipBackDuration", "/settings/video-playback/controls", Number("0", " s")),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.SkipForwardSeconds))] = new(typeof(SettingsVideoPlayerPage), "SkipForwardDuration", "/settings/video-playback/controls", Number("0", " s")),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.OpenTrailersExternally))] = new(typeof(SettingsVideoPlayerPage), "OpenTrailersExternally", "/settings/video-playback/controls", Switch),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.IntroSkipBehavior))] = new(typeof(SettingsVideoPlayerPage), "IntroSkipBehavior", "/settings/video-playback/episodes", _skipBehavior),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.OutroSkipBehavior))] = new(typeof(SettingsVideoPlayerPage), "OutroSkipBehavior", "/settings/video-playback/episodes", _skipBehavior),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.NetworkQuality))] = new(typeof(SettingsVideoPlayerPage), "NetworkQuality", "/settings/video-playback/quality", Quality),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.CellularQuality))] = new(typeof(SettingsVideoPlayerPage), "CellularQuality", "/settings/video-playback/quality", Quality),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.NextEpisodeBehavior))] = new(typeof(SettingsVideoPlayerPage), "NextEpisodeBehavior", "/settings/video-playback/episodes", Keys(("PlayAfterCountdown", "NextEpisodePlayAfterCountdown"), ("WaitForChoice", "NextEpisodeWaitForChoice"), ("ClosePlayer", "NextEpisodeClosePlayer"))),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.NextEpisodeOfferTiming))] = new(typeof(SettingsVideoPlayerPage), "NextEpisodeOfferTiming", "/settings/video-playback/episodes", Keys(("EndOfEpisode", "NextEpisodeOfferAtEnd"), ("DuringCredits", "NextEpisodeOfferDuringCredits"))),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.InactivityPromptAfterEpisodes))] = new(typeof(SettingsVideoPlayerPage), "InactivityPrompt", "/settings/video-playback/episodes", InactivityPrompt),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.RememberTrackSelection))] = new(typeof(SettingsTrackSelectionPage), "RememberTrackSelection", "/settings/video-playback/tracks", Switch),
        [SettingIds.VideoPlayer(nameof(VideoPlayerSettingsDto.PlayThemeSongs))] = new(typeof(SettingsVideoPlayerPage), "PlayThemeSongs", "/settings/video-playback/theme-songs", Switch),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.PreferredAudioLanguage))] = new(typeof(SettingsTrackSelectionPage), "PreferredAudioLanguage", "/settings/video-playback/tracks", Language),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.FallbackAudioLanguage))] = new(typeof(SettingsTrackSelectionPage), "FallbackAudioLanguage", "/settings/video-playback/tracks", Language),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.SubtitleWhenPreferredAudio))] = new(typeof(SettingsTrackSelectionPage), "SubtitleWhenPreferredAudio", "/settings/video-playback/tracks", _subtitles),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.SubtitleLanguageWhenPreferredAudio))] = new(typeof(SettingsTrackSelectionPage), "SubtitleLanguageWhenPreferredAudio", "/settings/video-playback/tracks", Language),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.SubtitleWhenOtherAudio))] = new(typeof(SettingsTrackSelectionPage), "SubtitleWhenOtherAudio", "/settings/video-playback/tracks", _subtitles),
        [SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.SubtitleLanguageWhenOtherAudio))] = new(typeof(SettingsTrackSelectionPage), "SubtitleLanguageWhenOtherAudio", "/settings/video-playback/tracks", Language),
        [SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.MinResumePercent))] = new(typeof(PlaybackPolicySettingsFields), "MinResumePercent", "/settings/video-playback/resume", Number("0", " %")),
        [SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.MinResumeDurationSeconds))] = new(typeof(PlaybackPolicySettingsFields), "MinResumeDurationSeconds", "/settings/video-playback/resume", Number("0", " s")),
        [SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.CompletedThresholdPercent))] = new(typeof(PlaybackPolicySettingsFields), "CompletedThresholdPercent", "/settings/video-playback/resume", Number("0", " %")),
        [SettingIds.VideoPolicy(nameof(VideoPlaybackPolicySettingsDto.ContinueWatchingMaxAgeDays))] = new(typeof(PlaybackPolicySettingsFields), "ContinueWatchingMaxAgeDays", "/settings/video-playback/resume", Number("0")),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LoudnessEnabled))] = new(typeof(SettingsAudioPlayerPage), "EnableLoudness", "/settings/audio-player/sound", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LoudnessTargetLufs))] = new(typeof(SettingsAudioPlayerPage), "TargetLoudness", "/settings/audio-player/sound", Number("0", " LUFS")),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LoudnessPreampDb))] = new(typeof(SettingsAudioPlayerPage), "PreAmp", "/settings/audio-player/sound", Number("0.0", " dB")),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.LimiterEnabled))] = new(typeof(SettingsAudioPlayerPage), "EnableLimiter", "/settings/audio-player/sound", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.EqEnabled))] = new(typeof(SettingsAudioPlayerPage), "EnableEqualizer", "/settings/audio-player/sound", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.EqPresetName))] = new(typeof(SettingsAudioPlayerPage), "Preset", "/settings/audio-player/sound", Keys(("flat", "PresetFlat"), ("bass-boost", "PresetBassBoost"), ("treble-boost", "PresetTrebleBoost"), ("vocal", "PresetVocal"), ("rock", "PresetRock"), ("electronic", "PresetElectronic"), ("custom", "PresetCustom"))),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.CrossfadeDuration))] = new(typeof(SettingsAudioPlayerPage), "Crossfade", "/settings/audio-player/sound", Crossfade),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.AdaptiveCrossfade))] = new(typeof(SettingsAudioPlayerPage), "AdaptiveCrossfade", "/settings/audio-player/sound", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.AutoplayEnabled))] = new(typeof(SettingsAudioPlayerPage), "AutoplayDescription", "/settings/audio-player/playback", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.StreamingQualityWifi))] = new(typeof(SettingsAudioPlayerPage), "QualityWifi", "/settings/audio-player/quality", Bitrate),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.StreamingQualityMobile))] = new(typeof(SettingsAudioPlayerPage), "QualityMobile", "/settings/audio-player/quality", Bitrate),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.RememberMusicSession))] = new(typeof(SettingsAudioPlayerPage), "RememberMusicSession", "/settings/audio-player/playback", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.ShowFullscreenOnPlay))] = new(typeof(SettingsAudioPlayerPage), "ShowFullscreenOnPlay", "/settings/audio-player/playback", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.KeepScreenOn))] = new(typeof(SettingsAudioPlayerPage), "KeepScreenOn", "/settings/audio-player/playback", Switch),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.SkipBackSeconds))] = new(typeof(SettingsAudioPlayerPage), "SkipBackDuration", "/settings/audio-player/playback", Number("0", " s")),
        [SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.SkipForwardSeconds))] = new(typeof(SettingsAudioPlayerPage), "SkipForwardDuration", "/settings/audio-player/playback", Number("0", " s")),
        [SettingIds.AudioPolicy(nameof(AudioPlaybackPolicySettingsDto.CompletedThresholdPercent))] = new(typeof(PlaybackPolicySettingsFields), "MusicCompletedThresholdPercent", "/settings/audio-player/playback", Number("0", " %")),
        [SettingIds.Interface(InterfaceSettingNames.Language)] = new(typeof(Settings), "Language", "/settings/interface/appearance", Language, "Settings.Language"),
        [SettingIds.Interface(InterfaceSettingNames.Theme)] = new(typeof(AppearanceSettingsPanel), "Theme", "/settings/interface/appearance", Theme, "AppearanceSettingsPanel.Theme"),
        [SettingIds.Interface(InterfaceSettingNames.Corners)] = new(typeof(AppearanceSettingsPanel), "Corners", "/settings/interface/appearance", Keys(("Square", "Corners_Square"), ("Default", "Corners_Default"), ("Round", "Corners_Round")), "AppearanceSettingsPanel.Corners"),
        [SettingIds.Interface(InterfaceSettingNames.MediaPages)] = new(typeof(InterfaceSettingsSplit), "MediaPages", "/settings/interface/media-pages", Text),
        [SettingIds.Interface(InterfaceSettingNames.MusicPlayer)] = new(typeof(InterfaceSettingsSplit), "AudioPlayer", "/settings/interface/music-player", Text),
        [SettingIds.Interface(InterfaceSettingNames.VideoPlayer)] = new(typeof(InterfaceSettingsSplit), "VideoPlayer", "/settings/interface/video-player", Text),
        [SettingIds.Interface(InterfaceSettingNames.Cards)] = new(typeof(InterfaceSettingsSplit), "Cards", "/settings/interface/cards", Text),
        [SettingIds.Interface(InterfaceSettingNames.Navigation)] = new(typeof(NavigationSettingsSplit), "Shortcuts", "/settings/navigation/shortcuts", Text),
        [SettingIds.Interface(InterfaceSettingNames.Home)] = new(typeof(InterfaceSettingsSplit), "Home", "/settings/interface/home", Text),
        [SettingIds.Interface(InterfaceSettingNames.Explore)] = new(typeof(NavigationSettingsSplit), "Explore", "/settings/navigation/explore", Text),
        [SettingIds.Interface(InterfaceSettingNames.MySpace)] = new(typeof(NavigationSettingsSplit), "MySpace", "/settings/navigation/my-space", Text),
        [SettingIds.AudioPolicy(nameof(AudioPlaybackPolicySettingsDto.CompletedMinDurationSeconds))] = new(typeof(PlaybackPolicySettingsFields), "MusicCompletedMinDurationSeconds", "/settings/audio-player/playback", Number("0", " s")),
    };

    /// <summary>The bands go with the preset: they are chosen and released together.</summary>
    public static IReadOnlySet<string> Unlisted { get; } =
        new HashSet<string> { SettingIds.AudioPlayer(nameof(AudioPlayerSettingsDto.EqBands)) };

    /// <summary>
    /// Name and personal page of the settings whose row goes by the same id. The interface
    /// settings are not here: their rows are in <see cref="SettingsCatalog"/> already.
    /// </summary>
    public static IEnumerable<(string Id, SettingsCatalogText Label, string Href)> All =>
        _entries.Where(e => !e.Key.StartsWith(SettingIds.Interface(""), StringComparison.Ordinal)).Select(e => (e.Key, new SettingsCatalogText(e.Value.Texts, e.Value.LabelKey), e.Value.Href));

    public static bool IsListed(SettingOverrideDto choice) => _entries.ContainsKey(SettingIds.Of(choice.Section, choice.Name));

    /// <summary>Address of the row of the setting.</summary>
    public static string Href(SettingOverrideDto choice)
    {
        var id = SettingIds.Of(choice.Section, choice.Name);
        return $"{_entries[id].Href}#{SettingIds.Anchor(_entries[id].RowId ?? id)}";
    }

    /// <summary>The sub-page of the setting.</summary>
    public static SettingsCatalogPage Page(SettingOverrideDto choice)
    {
        var href = _entries[SettingIds.Of(choice.Section, choice.Name)].Href;
        return SettingsCatalog.Pages.Single(page => page.Href == href);
    }

    public string Label(SettingOverrideDto choice)
    {
        var entry = _entries[SettingIds.Of(choice.Section, choice.Name)];
        return localizers.Create(entry.Texts)[entry.LabelKey];
    }

    public string Value(SettingOverrideDto choice) => Format(choice, choice.Value);

    public string Inherited(SettingOverrideDto choice) => Format(choice, choice.Inherited);

    /// <summary>Name of one setting of a page that is personal as a whole, with what it is limited to.</summary>
    public string DetailLabel(SettingOverrideDto choice, SettingOverrideDetailDto detail)
    {
        var label = DetailText(choice, detail.Name) ?? detail.Name;
        return detail.Scopes.Count == 0
            ? label
            : $"{label} ({string.Join(", ", detail.Scopes.Select(scope => DetailText(choice, $"Scope_{scope}") ?? DetailText(choice, $"MediaPageKind_{scope}") ?? scope))})";
    }

    public string DetailValue(SettingOverrideDto choice, SettingOverrideDetailDto detail) => FormatDetail(choice, detail.Name, detail.Value);

    public string DetailInherited(SettingOverrideDto choice, SettingOverrideDetailDto detail) => FormatDetail(choice, detail.Name, detail.Inherited);

    private string FormatDetail(SettingOverrideDto choice, string name, JsonNode? value)
    {
        switch (value)
        {
            case null:
                return "-";
            case JsonArray { Count: 0 }:
                return localizers.Create(typeof(SettingOverridesList))["None"];
            case JsonArray values:
                return string.Join(", ", values.Select(item => FormatDetail(choice, name, item)));
            // An entry whose name is not told: only what it is.
            case JsonObject entry:
                return DetailText(choice, $"Kind{entry["kind"]}") ?? "-";
        }

        if (value.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
            return localizers.Create(typeof(SharedResource))[value.GetValue<bool>() ? "Enabled" : "Disabled"];

        var text = value.ToString();
        if (name.StartsWith("Rows", StringComparison.Ordinal))
            return HomeLayoutRowTitleHelper.Localize(localizers.Create(typeof(Home)), text);

        if (name.StartsWith("Cards", StringComparison.Ordinal) && CardPageCatalog.Find(text) is { } card)
            return localizers.Create(card.Texts)[card.TitleKey];

        if (name is "Items" || name.StartsWith("Cards", StringComparison.Ordinal))
        {
            var key = text == WishesDto.DefaultTitle ? CustomNavHrefHelper.DefaultWishesTitleKey : CustomNavRoutes.Find(text)?.LabelKey;
            return key is null ? text : localizers.Create(typeof(CustomNavStrings))[key];
        }

        if (name == "FeedRowTitle")
            return text;

        // The pages name their options after the setting, each in its own way.
        var single = name.TrimEnd('s');
        return new[] { $"{name}_{text}", $"{name}{text}", $"{single}_{text}", $"{single}{text}", $"MediaPageRow_{text}", $"Accent_{text}", $"Scope{text}", $"FeedRowScope{text}" }
            .Select(key => DetailText(choice, key))
            .FirstOrDefault(found => found is not null) ?? text;
    }

    private string? DetailText(SettingOverrideDto choice, string key)
    {
        Type[] sources = choice.Name switch
        {
            InterfaceSettingNames.Navigation => [typeof(CustomNavLayoutFields), typeof(SettingOverridesList)],
            InterfaceSettingNames.Explore or InterfaceSettingNames.MySpace => [typeof(SettingOverridesList), typeof(CustomNavLayoutFields)],
            InterfaceSettingNames.Cards => [typeof(MediaCardStylePanel)],
            InterfaceSettingNames.Home => [typeof(SettingOverridesList)],
            _ => [typeof(AppearanceSettingsPanel)]
        };
        return sources
            .Select(source => localizers.Create(source)[key])
            .FirstOrDefault(found => !found.ResourceNotFound)?.Value;
    }

    private string Format(SettingOverrideDto choice, JsonNode? value)
    {
        // Types of device may each have their own value.
        if (value is JsonArray values)
            return string.Join(", ", values.Select(item => Format(choice, item)));

        var entry = _entries[SettingIds.Of(choice.Section, choice.Name)];
        return entry.Format(new ValueContext(
            value,
            localizers.Create(entry.Texts),
            localizers.Create(typeof(SharedResource)),
            localizers.Create(typeof(K7ThemePicker))));
    }

    private static string Text(ValueContext context) => context.Value?.ToString() ?? "-";

    private static string Switch(ValueContext context) =>
        context.Shared[context.Value?.GetValue<bool>() == true ? "Enabled" : "Disabled"];

    private static Func<ValueContext, string> Number(string format, string unit = "") =>
        context => ReadNumber(context).ToString(format, CultureInfo.CurrentCulture) + unit;

    private static Func<ValueContext, string> Keys(params (string Value, string Key)[] keys) => context =>
    {
        var value = Text(context);
        var key = keys.FirstOrDefault(k => string.Equals(k.Value, value, StringComparison.OrdinalIgnoreCase)).Key;
        return key is null ? value : context.Texts[key];
    };

    private static string Quality(ValueContext context) => Text(context) switch
    {
        "Auto" => context.Texts["QualityAuto"],
        "Original" => context.Texts["QualityOriginal"],
        var rung => $"{rung.TrimStart('P')}p"
    };

    private static string FontFamily(ValueContext context) => Text(context) switch
    {
        "Default" => context.Texts["FontDefault"],
        "SansSerif" => "Sans-serif",
        var family => family
    };

    private static string InactivityPrompt(ValueContext context) =>
        ReadNumber(context) is var count and > 0
            ? string.Format(context.Texts["InactivityPromptAfterEpisodes"], count)
            : context.Texts["InactivityPromptDisabled"];

    private static string Crossfade(ValueContext context) =>
        ReadNumber(context) is var seconds and > 0
            ? $"{seconds.ToString("0", CultureInfo.CurrentCulture)} s"
            : context.Texts["CrossfadeGapless"];

    private static string Bitrate(ValueContext context) =>
        ReadNumber(context) is var kbps and > 0 ? $"{kbps:0} kbps" : context.Texts["Original"];

    private static string Language(ValueContext context)
    {
        var code = context.Value?.ToString();
        return string.IsNullOrEmpty(code)
            ? "-"
            : code == TrackSelectionLanguages.Original
                ? context.Texts["OriginalLanguage"]
                : SupportedLanguages.GetDisplayLabel(code);
    }

    private static string Theme(ValueContext context)
    {
        var name = context.Themes[$"ThemeName_{Text(context)}"];
        return name.ResourceNotFound ? Text(context) : name.Value;
    }

    private static double ReadNumber(ValueContext context) =>
        double.TryParse(context.Value?.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;

    private sealed record Entry(Type Texts, string LabelKey, string Href, Func<ValueContext, string> Format, string? RowId = null);

    private readonly record struct ValueContext(JsonNode? Value, IStringLocalizer Texts, IStringLocalizer Shared, IStringLocalizer Themes);
}
