using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Settings;

public static class ServerSettingKeys
{
    public static readonly SettingKey<bool> SetupCompleted = new("SetupCompleted");
    public static readonly SettingKey<string> SetupTokenHash = new("SetupTokenHash");
    /// <summary>
    /// Plaintext setup token kept only until first-run setup completes, so it can be re-logged on every restart.
    /// Removed together with <see cref="SetupTokenHash"/> when setup finishes.
    /// </summary>
    public static readonly SettingKey<string> SetupToken = new("SetupToken");
    public static readonly SettingKey<string> DefaultLanguage = new("DefaultLanguage", "en");
    public static readonly SettingKey<string> DefaultTheme = new("DefaultTheme", "default-dark");

    /// <summary>JSON list of the themes made by an administrator and offered to every account.</summary>
    public static readonly SettingKey<string> ServerThemes = new("ServerThemes");
    public static readonly SettingKey<string> DefaultCardStyle = new("DefaultCardStyle");

    /// <summary>JSON of the default media pages and players, for accounts that did not set them up.</summary>
    public static readonly SettingKey<string> DefaultSkins = new("DefaultSkins");
    public static readonly SettingKey<int> BackgroundTaskWorkerCount = new("BackgroundTaskWorkerCount", BackgroundTaskScheduling.DefaultWorkerCount);

    /// <summary>Stops all background processing without losing the worker count to come back to.</summary>
    public static readonly SettingKey<bool> BackgroundTasksPaused = new("BackgroundTasksPaused");

    /// <summary>
    /// Operator-configured parallelism per lane. Stored under a new key: the previous
    /// "BackgroundTaskConcurrencyLimits" was a free-form dictionary keyed by group name and cannot be
    /// mapped one-to-one onto the typed lanes.
    /// </summary>
    public static readonly SettingKey<Dictionary<BackgroundTaskLane, int>> BackgroundTaskLaneLimits = new("BackgroundTaskLaneLimits", new());
    public static readonly SettingKey<string> HomeLayout = new("HomeLayout");
    public static readonly SettingKey<string> CustomNavLayout = new("CustomNavLayout");
    public static readonly SettingKey<string> ExploreCards = new("ExploreCards");
    public static readonly SettingKey<string> MySpaceCards = new("MySpaceCards");
    public static readonly SettingKey<string> FeatureFlags = new("FeatureFlags");
    public static readonly SettingKey<string> VideoPlayerSettings = new("VideoPlayerSettings");
    public static readonly SettingKey<string> AudioPlayerSettings = new("AudioPlayerSettings");
    public static readonly SettingKey<string> VideoPlaybackPolicy = new("VideoPlaybackPolicy");
    public static readonly SettingKey<string> AudioPlaybackPolicy = new("AudioPlaybackPolicy");
    public static readonly SettingKey<string> TrackSelectionPreferences = new("TrackSelectionPreferences");
    public static readonly SettingKey<string> AudioMuseAi = new("AudioMuseAi");

    /// <summary>
    /// When K7 last started an AudioMuse analysis. Albums with file activity after it are the
    /// ones the next automatic analysis sends. Absent until the first analysis K7 starts.
    /// </summary>
    public static readonly SettingKey<DateTimeOffset?> AudioMuseLastAnalysis = new("AudioMuseLastAnalysis");

    /// <summary>When K7 last started an AudioMuse analysis of the whole library.</summary>
    public static readonly SettingKey<DateTimeOffset?> AudioMuseLastFullAnalysis = new("AudioMuseLastFullAnalysis");

    /// <summary>JSON of the discovery and media request settings.</summary>
    public static readonly SettingKey<string> Discovery = new("Discovery");

    /// <summary>JSON of the rows the Discover page shows to an account that chose nothing.</summary>
    public static readonly SettingKey<string> DiscoveryPreferences = new("DiscoveryPreferences");

    /// <summary>JSON of the picture and the color of the Discover card of Explore. Absent while they are automatic.</summary>
    public static readonly SettingKey<string> DiscoveryCard = new("DiscoveryCard");

    public static readonly SettingKey<string> Scrobbling = new("Scrobbling");
    public static readonly SettingKey<string> TranscodeSettings = new("TranscodeSettings");
    public static readonly SettingKey<string> FederationSocialPolicy = new("FederationSocialPolicy");
    public static readonly SettingKey<string> PasswordPolicy = new("PasswordPolicy");

    /// <summary>
    /// HMAC key for diagnostic archives. Stable labels match across client and server excerpts.
    /// Never copied into an archive.
    /// </summary>
    public static readonly SettingKey<string> DiagnosticRedactionKey = new("DiagnosticRedactionKey");

    /// <summary>
    /// True once the copies of the server defaults that accounts used to store are cut down to
    /// their own choices.
    /// </summary>
    public static readonly SettingKey<bool> UserSettingsStoreChoicesOnly = new("UserSettingsStoreChoicesOnly");
}
