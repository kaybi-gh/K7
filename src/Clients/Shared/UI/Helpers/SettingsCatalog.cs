using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Layout;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Pages.Admin.Panels;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>A text of the interface: the page it belongs to, and its resource key.</summary>
public sealed record SettingsCatalogText(Type Source, string Key)
{
    /// <summary>Name of the setting with this label, also the key of its search keywords.</summary>
    public string Id => $"{Source.Name}.{Key}";
}

/// <summary>One page or sub-page of the settings. A sub-page names the page it belongs to.</summary>
public sealed record SettingsCatalogPage(string Href, SettingsCatalogText Title, SettingsCatalogText? Parent = null)
{
    /// <summary>True for a page of the server, false for the settings of the account.</summary>
    public bool IsServer => Href.StartsWith("/admin/", StringComparison.Ordinal);

    /// <summary>A guest account sees this page.</summary>
    public bool Guest { get; init; }

    /// <summary>Only the applications have this page, not the browser.</summary>
    public bool NativeOnly { get; init; }
}

/// <summary>One setting and the page that holds it. <paramref name="Id"/> is the <c>SettingId</c> of its row.</summary>
public sealed record SettingsCatalogSetting(string Id, SettingsCatalogText Label, SettingsCatalogPage Page)
{
    public string Href => $"{Page.Href}#{SettingIds.Anchor(Id)}";
}

/// <summary>
/// Every page of the settings and the settings worth finding by name. Names come from the pages
/// themselves. To list a setting, give its row a <c>SettingId</c> made of the resource type and
/// the key of its label, and add the key to its page here: a test compares both sides.
/// </summary>
public static class SettingsCatalog
{
    private static readonly SettingsCatalogText _interface = new(typeof(InterfaceSettingsSplit), "Title");
    private static readonly SettingsCatalogText _navigation = new(typeof(NavigationSettingsSplit), "Title");
    private static readonly SettingsCatalogText _audio = new(typeof(SettingsAudioPlayerPage), "Title");
    private static readonly SettingsCatalogText _video = new(typeof(SettingsVideoPlayerPage), "PageTitle");
    private static readonly SettingsCatalogText _account = new(typeof(SettingsLayout), "Account");
    private static readonly SettingsCatalogText _device = new(typeof(SettingsLayout), "Device");
    private static readonly SettingsCatalogText _experience = new(typeof(SettingsLayout), "GroupExperience");
    private static readonly SettingsCatalogText _social = new(typeof(SettingsLayout), "GroupSocial");
    private static readonly SettingsCatalogText _visibleContent = new(typeof(VisibleContentSplit), "Title");
    private static readonly SettingsCatalogText _content = new(typeof(AdminLayout), "GroupContent");
    private static readonly SettingsCatalogText _members = new(typeof(AdminLayout), "GroupMembers");
    private static readonly SettingsCatalogText _activity = new(typeof(AdminLayout), "GroupActivity");
    private static readonly SettingsCatalogText _health = new(typeof(AdminLayout), "GroupSystem");
    private static readonly SettingsCatalogText _integrations = new(typeof(AdminLayout), "GroupIntegrations");
    private static readonly SettingsCatalogText _requests = new(typeof(AdminLayout), "MediaRequests");
    private static readonly SettingsCatalogText _shares = new(typeof(AdminLayout), "Shares");
    private static readonly SettingsCatalogText _retrospectives = new(typeof(AdminLayout), "Retrospectives");

    public static IReadOnlyList<SettingsCatalogPage> Pages { get; } =
    [
        new("/settings/account/profile", new(typeof(SettingsAccountPage), "SectionProfile"), _account),
        new("/settings/account/authentication", new(typeof(SettingsAccountPage), "SectionAuthentication"), _account),
        new("/settings/account/sessions", new(typeof(SettingsAccountPage), "SectionSessions"), _account),
        new("/settings/account/preferences", new(typeof(SettingsAccountPage), "SectionPreferences"), _account),
        new("/settings/account/danger", new(typeof(SettingsAccountPage), "DangerZone"), _account),
        new("/settings/device/info", new(typeof(SettingsDevicePage), "IdentitySection"), _device) { Guest = true },
        new("/settings/device/local", new(typeof(SettingsDevicePage), "LocalDataSection"), _device) { Guest = true },
        new("/settings/device/troubleshooting", new(typeof(SettingsDevicePage), "TroubleshootingSection"), _device) { Guest = true },
        .. ExperiencePages("/settings/interface", "/settings/navigation", "/settings/audio-player", "/settings/video-playback"),
        new("/settings/video-playback/advanced", new(typeof(SettingsVideoPlayerPage), "AdvancedSection"), _video),
        new(VisibleContentSplit.LibrariesPath, new(typeof(VisibleContentSplit), "Libraries"), _visibleContent),
        new(VisibleContentSplit.HiddenPath, new(typeof(VisibleContentSplit), "Hidden"), _visibleContent),
        new("/settings/offline", new(typeof(SettingsLayout), "Offline"), _experience) { NativeOnly = true },
        new("/settings/social", new(typeof(SettingsLayout), "Federation"), _social),
        new("/settings/syncplay", new(typeof(SettingsLayout), "WatchTogetherSyncPlay"), _social),
        new("/settings/shared-profiles", new(typeof(SettingsLayout), "WatchTogetherSharedProfiles"), _social),
        new("/settings/external-clients", new(typeof(SettingsLayout), "ExternalClients"), _integrations),
        new("/settings/scrobbling", new(typeof(SettingsLayout), "Scrobbling"), _integrations),
        new("/settings/about", new(typeof(SettingsLayout), "About")) { Guest = true },

        new("/admin/dashboard", new(typeof(AdminLayout), "Dashboard")),
        new("/admin/requests", _requests),
        new("/admin/requests/settings/general", new(typeof(AdminRequestSettingsPanel), "GeneralTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/requests/settings/quotas", new(typeof(AdminRequestSettingsPanel), "QuotasTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/requests/settings/rights", new(typeof(AdminRequestSettingsPanel), "RightsTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/requests/settings/movies", new(typeof(AdminRequestSettingsPanel), "MoviesTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/requests/settings/series", new(typeof(AdminRequestSettingsPanel), "SeriesTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/requests/settings/music", new(typeof(AdminRequestSettingsPanel), "MusicTitle"), new(typeof(AdminRequestSettingsPanel), "Title")),
        new("/admin/playback-history", new(typeof(AdminLayout), "PlaybackHistory"), _activity),
        new("/admin/stats", new(typeof(AdminLayout), "Stats"), _activity),
        new("/admin/background-tasks", new(typeof(AdminLayout), "BackgroundTasks"), _health),
        new("/admin/diagnostics", new(typeof(AdminLayout), "Diagnostics"), _health),
        new("/admin/reports", new(typeof(AdminLayout), "Reports"), _health),
        new("/admin/libraries", new(typeof(AdminLayout), "Libraries"), _content),
        new("/admin/library-groups", new(typeof(AdminLayout), "LibraryGroups"), _content),
        new("/admin/shares", _shares, _content),
        new("/admin/shares/link-previews", new(typeof(AdminLinkPreviewsPanel), "Title"), _shares),
        new("/admin/retrospectives", _retrospectives, _content),
        new("/admin/retrospectives/settings", new(typeof(AdminRetrospectiveSettingsPanel), "Title"), _retrospectives),
        new("/admin/users", new(typeof(AdminLayout), "Users"), _members),
        new("/admin/devices", new(typeof(AdminLayout), "Devices"), _members),
        new("/admin/restrictions", new(typeof(AdminLayout), "Restrictions"), _members),
        new("/admin/authentication", new(typeof(AdminLayout), "Authentication"), _members),
        .. ExperiencePages("/admin/interface", "/admin/navigation", "/admin/audio-playback", "/admin/video-playback"),
        new("/admin/transcoding", new(typeof(AdminLayout), "Transcoding")),
        new("/admin/federation", new(typeof(AdminLayout), "Federation"), _integrations),
        new("/admin/notifications", new(typeof(AdminLayout), "Notifications"), _integrations),
        new("/admin/scrobbling", new(typeof(AdminLayout), "Scrobbling"), _integrations),
        new("/admin/api-keys", new(typeof(AdminLayout), "ApiKeys"), _integrations),
        new("/admin/music-intelligence", new(typeof(AdminLayout), "MusicIntelligence"), _integrations),
        new("/admin/media-services", new(typeof(AdminLayout), "MediaServices"), _integrations)
    ];

    public static IReadOnlyList<SettingsCatalogSetting> Settings { get; } =
    [
        .. Rows("/settings/account/profile", typeof(SettingsAccountPage), "DisplayName", "Email"),
        .. Rows("/settings/account/authentication", typeof(SettingsAccountPage), "Password", "TwoFactor", "Pin"),
        .. Rows("/settings/account/sessions", typeof(SettingsAccountPage), "SignOutOthers"),
        .. Rows("/settings/account/preferences", typeof(SettingsAccountPage), "Differences"),
        .. Rows("/settings/account/danger", typeof(SettingsAccountPage), "DeleteAccount"),
        .. Rows("/settings/device/info", typeof(SettingsDevicePage), "FormFactor", "Hdr"),
        .. Rows("/settings/device/local", typeof(SettingsDevicePage), "ServerUrl", "LocalSettings", "ClearAllPreferences"),
        .. Rows("/settings/device/troubleshooting", typeof(SettingsDevicePage), "Download", "Send"),
        .. Rows("/settings/interface/appearance", typeof(Settings), "Language"),
        .. Rows("/settings/interface/appearance", typeof(AppearanceSettingsPanel), "Theme", "AccentColor", "TextSize", "Corners", "MyThemes"),
        .. AppearanceRows("/settings/interface"),
        .. Rows("/settings/video-playback/theme-songs", typeof(SettingsVideoPlayerPage), "DisableThemeSongsOnDevice"),
        .. Rows("/settings/video-playback/advanced", typeof(SettingsVideoPlayerPage), "AudioPassthrough", "MpcExternalPlayer", "ExoBuffer", "HdmiAfr", "DolbyVision"),
        .. Rows("/settings/social", typeof(SettingsSocialPage), "ShareTitle", "ViewTitle", "ContributeToServerActivity", "BlurReviewsForUnwatchedMedia"),
        .. Rows("/settings/offline", typeof(SettingsOfflinePage), "MaxDownloadStorage", "MaxCacheStorage", "AllowWifi", "AllowMobileData", "LookaheadWifi", "LookaheadMobile"),

        .. Rows("/admin/requests/settings/general", typeof(AdminRequestSettingsPanel), "RequestsEnabled", "RequestableKinds", "IssuesEnabled"),
        .. Rows("/admin/requests/settings/rights", typeof(AdminRequestSettingsPanel), "RightsMovies", "RightsSeries", "RightsMusic", "RightAutoApproval", "RightProfile"),
        .. Rows("/admin/shares/link-previews", typeof(AdminLinkPreviewsPanel), "LinkPreviewArtwork", "LinkPreviewTitle", "LinkPreviewDescription", "ShareLinkPreviews"),
        .. Rows("/admin/retrospectives/settings", typeof(AdminRetrospectiveSettingsPanel), "Enabled", "PublicLinks"),
        .. Rows("/admin/authentication", typeof(AdminAuthenticationPanel), "RequiredLength", "RequiredUniqueChars", "RequireDigit", "RequireLowercase", "RequireUppercase", "RequireNonAlphanumeric"),
        .. Rows("/admin/interface/appearance", typeof(AdminGeneralPanel), "DefaultLanguage", "ServerThemes"),
        .. Rows("/admin/interface/appearance", typeof(AppearanceSettingsPanel), "Theme", "Corners"),
        .. Rows("/admin/interface/discover", typeof(AdminDiscoverRowsPanel), "DiscoverEnabled", "DiscoverKinds", "CatalogCache", "MusicPreviewsEnabled"),
        .. AppearanceRows("/admin/interface"),
        .. Rows("/admin/transcoding", typeof(AdminTranscodingPanel), "EncoderMode", "EnableHdrTonemap", "MaxConcurrentTranscodes", "TranscodeTempQuotaMb", "EncoderThrottleBufferSegments", "HardwareEncoders"),
        .. Rows("/admin/federation", typeof(AdminFederationPanel), "FederationToggle", "InvitationsToggle", "SocialPolicyEnabled"),
        .. Rows("/admin/scrobbling", typeof(AdminScrobblingPanel), "Enabled", "AllowUserLocalWebhooks"),
        .. Rows("/admin/music-intelligence", typeof(AdminMusicIntelligencePanel), "Enabled", "InstantPlaylistEnabled", "AutoAnalysisEnabled", "AutoAnalysisDelay", "FullAnalysisInterval"),

        .. InheritedSettingTexts.All.Select(setting => new SettingsCatalogSetting(setting.Id, setting.Label, Page(setting.Href))),
        .. InheritedSettingTexts.All.Select(setting => new SettingsCatalogSetting(setting.Id, setting.Label, Page(SettingsMirror.GetCounterpart(setting.Href, out _)!)))
    ];

    /// <summary>The sub-pages the account and the server both have, under their own addresses.</summary>
    private static IEnumerable<SettingsCatalogPage> ExperiencePages(string interfacePath, string navigationPath, string audioPath, string videoPath)
    {
        yield return Interface(InterfaceSettingsSections.Appearance, "Appearance", guest: true);
        yield return Interface(InterfaceSettingsSections.Home, "Home");
        yield return Interface(InterfaceSettingsSections.Discover, "Discover");
        yield return Interface(InterfaceSettingsSections.MediaPages, "MediaPages", guest: true);
        yield return Interface(InterfaceSettingsSections.Cards, "Cards", guest: true);
        yield return Interface(InterfaceSettingsSections.AudioPlayer, "AudioPlayer", guest: true);
        yield return Interface(InterfaceSettingsSections.VideoPlayer, "VideoPlayer", guest: true);

        yield return Navigation(NavigationSettingsSections.Explore, "Explore");
        yield return Navigation(NavigationSettingsSections.MySpace, "MySpace");
        yield return Navigation(NavigationSettingsSections.Shortcuts, "Shortcuts");

        yield return Audio(AudioSettingsSections.Sound, "SoundSection");
        yield return Audio(AudioSettingsSections.Playback, "PlaybackSection");
        yield return Audio(AudioSettingsSections.Quality, "StreamingQuality");

        yield return new($"{videoPath}/{VideoSettingsSections.Tracks}", new(typeof(SettingsTrackSelectionPage), "SectionTitle"), _video);
        yield return Video(VideoSettingsSections.Subtitles, "SubtitleSection");
        yield return Video(VideoSettingsSections.Quality, "QualitySection");
        yield return Video(VideoSettingsSections.Controls, "ControlsSection");
        yield return Video(VideoSettingsSections.Episodes, "EpisodesSection");
        yield return Video(VideoSettingsSections.Resume, "ResumeSectionTitle");
        yield return Video(VideoSettingsSections.ThemeSongs, "ThemeSongsSection");

        SettingsCatalogPage Interface(string section, string key, bool guest = false) =>
            new($"{interfacePath}/{section}", new(typeof(InterfaceSettingsSplit), key), _interface) { Guest = guest };

        SettingsCatalogPage Navigation(string section, string key) =>
            new($"{navigationPath}/{section}", new(typeof(NavigationSettingsSplit), key), _navigation);

        SettingsCatalogPage Audio(string section, string key) =>
            new($"{audioPath}/{section}", new(typeof(SettingsAudioPlayerPage), key), _audio);

        SettingsCatalogPage Video(string section, string key) =>
            new($"{videoPath}/{section}", new(typeof(SettingsVideoPlayerPage), key), _video);
    }

    private static IEnumerable<SettingsCatalogSetting> AppearanceRows(string interfacePath) =>
    [
        .. Rows($"{interfacePath}/home", typeof(HomeRowList), "ShowSeeAll"),
        .. Rows($"{interfacePath}/discover", typeof(DiscoveryRowsEditor), "ShowSeeAll"),
        .. Rows($"{interfacePath}/media-pages", typeof(AppearanceSettingsPanel), "MediaPageHero", "MediaPageHeroSize", "MediaPagePoster", "MediaPageRows", "MediaPageBackground", "MediaPageView", "MediaPagePictures", "SeasonPage"),
        .. Rows($"{interfacePath}/cards", typeof(MediaCardStylePanel), "ShowTitle", "ShowSubtitle", "Details", "Placement", "Hover"),
        .. Rows($"{interfacePath}/music-player", typeof(AppearanceSettingsPanel), "AudioBackground", "AudioLayout", "AudioArtwork", "AudioProgress", "AudioAccent", "MiniPlayer"),
        .. Rows($"{interfacePath}/video-player", typeof(AppearanceSettingsPanel), "VideoControls", "VideoCenterControls", "VideoPoster", "VideoLogo", "VideoAccent")
    ];

    private static IEnumerable<SettingsCatalogSetting> Rows(string href, Type source, params string[] keys) =>
        keys.Select(key => new SettingsCatalogText(source, key))
            .Select(label => new SettingsCatalogSetting(label.Id, label, Page(href)));

    private static SettingsCatalogPage Page(string href) => Pages.Single(page => page.Href == href);
}
