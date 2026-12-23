namespace K7.Shared;

/// <summary>The stored name of a preference, whatever its value type.</summary>
public interface IPreferenceKey
{
    string Name { get; }
}

public sealed class PreferenceKey<T>(string name) : IPreferenceKey
{
    public string Name { get; } = name;
}

public static class PreferenceKeys
{
    public static readonly PreferenceKey<string> K7_SERVER_URL = new("BackendUrl");

    /// <summary>
    /// Shape of the home of the last user on this device (its rows, as JSON), so the home shows
    /// placeholders of the right shape as soon as the app opens.
    /// </summary>
    public static readonly PreferenceKey<string> HOME_SKELETON_SHAPE = new("HomeSkeletonShape");

    /// <summary>
    /// Appearance preferences of the last user on this device (JSON, with their id), so the app
    /// opens with their card style and asks for the right home feed before the server answers.
    /// </summary>
    public static readonly PreferenceKey<string> APPEARANCE_PREFERENCES_CACHE = new("AppearancePreferencesCache");
    public static readonly PreferenceKey<string> DEVICE_ID = new("DeviceId");
    public static readonly PreferenceKey<string> DEVICE_NAME = new("DeviceName");
    public static readonly PreferenceKey<string> DEVICE_ATTACHED_USER_ID = new("DeviceAttachedUserId");
    public static readonly PreferenceKey<double> PLAYER_VOLUME = new("PlayerVolume");
    public static readonly PreferenceKey<double> PLAYER_PLAYBACK_RATE = new("PlayerPlaybackRate");
    public static readonly PreferenceKey<bool> PLAYER_IS_MUTED = new("PlayerIsMuted");
    public static readonly PreferenceKey<bool> PLAYER_ADAPTIVE_CROSSFADE = new("PlayerAdaptiveCrossfade");
    public static readonly PreferenceKey<double> PLAYER_CROSSFADE_DURATION = new("PlayerCrossfadeDuration");
    public static readonly PreferenceKey<string> ACCESS_TOKEN = new("AccessToken");
    public static readonly PreferenceKey<string> REFRESH_TOKEN = new("RefreshToken");
    /// <summary>
    /// Absolute expiry (round-trip "O" format, UTC) of the stored access token, taken from the
    /// token response. K7 access tokens are encrypted (JWE), so the client cannot read "exp".
    /// </summary>
    public static readonly PreferenceKey<string> ACCESS_TOKEN_EXPIRES_AT = new("AccessTokenExpiresAt");
    /// <summary>
    /// JSON snapshot of the signed-in principal's claims (id, name, roles). Restores the
    /// session without the token endpoint while the stored access token is still valid.
    /// </summary>
    public static readonly PreferenceKey<string> SESSION_CLAIMS = new("SessionClaims");
    public static readonly PreferenceKey<string> SERVER_INFO = new("ServerInfo");
    public static readonly PreferenceKey<string> LOCAL_USERS = new("LocalUsers");
    public static readonly PreferenceKey<bool> SINGLE_USER_MODE = new("SingleUserMode");
    /// <summary>
    /// Identity user id unlocked for solo-device auto-login (PIN entered or no PIN).
    /// Solo mode must not restore a PIN-protected profile until this matches.
    /// </summary>
    public static readonly PreferenceKey<string> SINGLE_USER_UNLOCKED_USER_ID = new("SingleUserUnlockedUserId");
    public static readonly PreferenceKey<string> LAST_ACTIVE_USER_ID = new("LastActiveUserId");
    public static readonly PreferenceKey<string> ACTIVE_SHARED_PROFILE_ID = new("ActiveSharedProfileId");
    public static readonly PreferenceKey<string> LAST_ACTIVE_SHARED_PROFILE_ID = new("LastActiveSharedProfileId");
    public static readonly PreferenceKey<string> LAST_PROFILE_SELECT_KIND = new("LastProfileSelectKind");
    public static readonly PreferenceKey<string> LAST_PROFILE_SELECT_ID = new("LastProfileSelectId");
    public static readonly PreferenceKey<long> LAST_PROFILE_SELECT_AT = new("LastProfileSelectAt");
    public static readonly PreferenceKey<string> SHARED_PROFILES_CACHE = new("SharedProfilesCache");
    public static readonly PreferenceKey<string> PINNED_SHARED_PROFILE_IDS = new("PinnedSharedProfileIds");
    /// <summary>
    /// JSON list of profile-picker tokens (user:identityId, group:guid) for card order.
    /// </summary>
    public static readonly PreferenceKey<string> PROFILE_PICKER_ORDER = new("ProfilePickerOrder");
    /// <summary>
    /// JSON list of identity user ids hidden on the profile picker. The account stays on the device.
    /// </summary>
    public static readonly PreferenceKey<string> HIDDEN_PROFILE_PICKER_USER_IDS = new("HiddenProfilePickerUserIds");
    public static readonly PreferenceKey<long> MAX_DOWNLOAD_STORAGE_BYTES = new("MaxDownloadStorageBytes");
    public static readonly PreferenceKey<long> MAX_CACHE_STORAGE_BYTES = new("MaxCacheStorageBytes");
    public static readonly PreferenceKey<bool> DOWNLOAD_ALLOW_MOBILE_DATA = new("DownloadAllowMobileData");
    public static readonly PreferenceKey<bool> DOWNLOAD_ALLOW_WIFI = new("DownloadAllowWifi");
    public static readonly PreferenceKey<int> CACHE_LOOKAHEAD_WIFI = new("CacheLookaheadWifi");
    public static readonly PreferenceKey<int> CACHE_LOOKAHEAD_MOBILE = new("CacheLookaheadMobile");

    // Loudness normalization
    public static readonly PreferenceKey<bool> LOUDNESS_ENABLED = new("LoudnessEnabled");
    public static readonly PreferenceKey<double> LOUDNESS_TARGET_LUFS = new("LoudnessTargetLufs");
    public static readonly PreferenceKey<double> LOUDNESS_PREAMP_DB = new("LoudnessPreampDb");
    public static readonly PreferenceKey<bool> LOUDNESS_LIMITER_ENABLED = new("LoudnessLimiterEnabled");

    // Equalizer
    public static readonly PreferenceKey<bool> EQ_ENABLED = new("EqEnabled");
    public static readonly PreferenceKey<string> EQ_BANDS_JSON = new("EqBandsJson");
    public static readonly PreferenceKey<string> EQ_PRESET_NAME = new("EqPresetName");

    /// <summary>Equalizer, preamp and limiter chosen on this device. The keys above hold what the player uses.</summary>
    public static readonly PreferenceKey<string> DEVICE_SOUND = new("DeviceSound");

    // Streaming quality
    public static readonly PreferenceKey<int> STREAMING_QUALITY_WIFI = new("StreamingQualityWifi");
    public static readonly PreferenceKey<int> STREAMING_QUALITY_MOBILE = new("StreamingQualityMobile");
    /// <summary>
    /// When false, this play sends AudioPassthrough=false so Dolby/DTS is remuxed
    /// instead of HDMI bitstream. Local device preference; not stored on the user
    /// or device record.
    /// </summary>
    public static readonly PreferenceKey<bool> VIDEO_AUDIO_PASSTHROUGH = new("VideoAudioPassthrough");
    /// <summary>
    /// ExoPlayer LoadControl size: auto (Exo default), default, large, extralarge.
    /// Local device preference.
    /// </summary>
    public static readonly PreferenceKey<string> VIDEO_EXO_BUFFER = new("VideoExoBuffer");
    /// <summary>
    /// HDMI auto frame rate on Android TV: disabled / device / tv.
    /// Local device preference. Empty means disabled on every device.
    /// </summary>
    public static readonly PreferenceKey<string> VIDEO_HDMI_AFR = new("VideoHdmiAfr");
    /// <summary>
    /// Android TV Dolby Vision decode: native / hevc (HDR10 base layer). Local device
    /// preference. Empty means the device default (TV=hevc, phone=native).
    /// </summary>
    public static readonly PreferenceKey<string> VIDEO_DV_DECODE = new("VideoDvDecode");
    /// <summary>
    /// Windows: launch MPC-HC / MPC-BE instead of the built-in player. Device-local.
    /// </summary>
    public static readonly PreferenceKey<bool> VIDEO_MPC_ENABLED = new("VideoMpcEnabled");
    public static readonly PreferenceKey<string> VIDEO_MPC_EXE_PATH = new("VideoMpcExePath");
    public static readonly PreferenceKey<string> VIDEO_MPC_WEB_HOST = new("VideoMpcWebHost");
    public static readonly PreferenceKey<int> VIDEO_MPC_WEB_PORT = new("VideoMpcWebPort");
    public static readonly PreferenceKey<string> VIDEO_MPC_EXTRA_ARGS = new("VideoMpcExtraArgs");
    /// <summary>
    /// Windows MPC: JSON map of library id to the local folder that mirrors that library root.
    /// </summary>
    public static readonly PreferenceKey<string> VIDEO_MPC_LIBRARY_PATHS = new("VideoMpcLibraryPaths");

    // Player UX
    public static readonly PreferenceKey<bool> SHOW_FULLSCREEN_ON_PLAY = new("ShowFullscreenOnPlay");
    public static readonly PreferenceKey<bool> KEEP_SCREEN_ON = new("KeepScreenOn");
    public static readonly PreferenceKey<int> SKIP_BACK_SECONDS = new("SkipBackSeconds");
    public static readonly PreferenceKey<int> SKIP_FORWARD_SECONDS = new("SkipForwardSeconds");
    public static readonly PreferenceKey<int> VIDEO_SKIP_BACK_SECONDS = new("VideoSkipBackSeconds");
    public static readonly PreferenceKey<int> VIDEO_SKIP_FORWARD_SECONDS = new("VideoSkipForwardSeconds");
    /// <summary>
    /// Admin-only native player HUD (dropped frames, HDMI Hz, decoders). Device-local.
    /// </summary>
    public static readonly PreferenceKey<bool> VIDEO_PLAYBACK_NERD_STATS = new("VideoPlaybackNerdStats");

    // Sleep timer
    public static readonly PreferenceKey<string> SLEEP_TIMER_MODE = new("SleepTimerMode");

    // Autoplay / Radio
    public static readonly PreferenceKey<bool> AUTOPLAY_ENABLED = new("AutoplayEnabled");
    public static readonly PreferenceKey<int> RADIO_DEVIATION_DEGREE = new("RadioDeviationDegree");

    // SyncPlay
    public static readonly PreferenceKey<bool> SYNCPLAY_ENABLED = new("SyncPlayEnabled");

    // Ambient media theme on serie/movie detail pages
    public static readonly PreferenceKey<bool> THEME_SONGS_DISABLED_ON_DEVICE = new("ThemeSongsDisabledOnDevice");

    // Opt-in page timing lines (Settings -> About -> Diagnostics, admins)
    public static readonly PreferenceKey<bool> PERF_TRACE_ENABLED = new("PerfTraceEnabled");

    // Page sidebar (admin / settings)
    public static readonly PreferenceKey<bool> PAGE_SIDEBAR_COLLAPSED = new("PageSidebarCollapsed");

    /// <summary>The settings pages show the options they keep folded by default.</summary>
    public static readonly PreferenceKey<bool> SHOW_ADVANCED_SETTINGS = new("ShowAdvancedSettings");

    /// <summary>JSON map: table persistence key -> keys of the columns hidden in its column picker.</summary>
    public static readonly PreferenceKey<string> DATA_TABLE_HIDDEN_COLUMNS = new("DataTableHiddenColumns");

    // Desktop window chrome (MAUI Windows)
    public static readonly PreferenceKey<int> WINDOW_X = new("WindowX");
    public static readonly PreferenceKey<int> WINDOW_Y = new("WindowY");
    public static readonly PreferenceKey<int> WINDOW_WIDTH = new("WindowWidth");
    public static readonly PreferenceKey<int> WINDOW_HEIGHT = new("WindowHeight");
    public static readonly PreferenceKey<bool> WINDOW_MAXIMIZED = new("WindowMaximized");

    // Custom navigation snapshot so the bar can paint before the network round trip.
    public static readonly PreferenceKey<string> CUSTOM_NAV_CACHE = new("CustomNavCache");
    public static readonly PreferenceKey<string> CUSTOM_NAV_BAR_MEASURE = new("CustomNavBarMeasure");

    // Which My Space entries the account gets and their counts, so the hub paints whole at once.
    public static readonly PreferenceKey<string> MY_SPACE_CACHE = new("MySpaceCache");

    // The cards of Explore (library groups, Discover, other users), so the page paints at once.
    public static readonly PreferenceKey<string> EXPLORE_CACHE = new("ExploreCache");

    /// <summary>The tab of the Discover page last opened on this device: movies, series or music.</summary>
    public static readonly PreferenceKey<string> DISCOVER_KIND = new("DiscoverKind");

    /// <summary>The filters last left on the page "My requests" of this device: kind and state.</summary>
    public static readonly PreferenceKey<string> MY_REQUESTS_FILTERS = new("MyRequestsFilters");

    /// <summary>The filters and the order last left on the requests page of the administrators, on this device.</summary>
    public static readonly PreferenceKey<string> ADMIN_REQUESTS_FILTERS = new("AdminRequestsFilters");
}
