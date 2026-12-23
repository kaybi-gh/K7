namespace K7.Server.Domain.Settings;

public static class UserSettingKeys
{
    public static readonly SettingKey<string> Language = new("Language");
    public static readonly SettingKey<string> GeneralPreferences = new("GeneralPreferences");
    public static readonly SettingKey<string> Appearance = new("Appearance");
    public static readonly SettingKey<string> HomeLayout = new("HomeLayout");
    public static readonly SettingKey<string> CustomNavLayout = new("CustomNavLayout");
    public static readonly SettingKey<string> ExploreCards = new("ExploreCards");
    public static readonly SettingKey<string> MySpaceCards = new("MySpaceCards");
    public static readonly SettingKey<string> VideoPlayerSettings = new("VideoPlayerSettings");
    public static readonly SettingKey<string> DiscoveryPreferences = new("DiscoveryPreferences");
    public static readonly SettingKey<string> DiscoveryVisibility = new("DiscoveryVisibility");
    public static readonly SettingKey<string> AudioPlayerSettings = new("AudioPlayerSettings");
    public static readonly SettingKey<string> VideoPlaybackPolicy = new("VideoPlaybackPolicy");
    public static readonly SettingKey<string> AudioPlaybackPolicy = new("AudioPlaybackPolicy");
    public static readonly SettingKey<string> TrackSelectionPreferences = new("TrackSelectionPreferences");
    public static readonly SettingKey<string> SyncPlayPreferences = new("SyncPlayPreferences");
    public static readonly SettingKey<string> SharedProfilePreferences = new("SharedProfilePreferences");
    public static readonly SettingKey<string> FederationPrivacy = new("FederationPrivacy");
    public static readonly SettingKey<string> ReviewPreferences = new("ReviewPreferences");

    /// <summary>
    /// Quotas and request rights an administrator set for the account, apart from the server.
    /// Written by administrators only: no endpoint lets the account change it.
    /// </summary>
    public static readonly SettingKey<string> MediaRequestPolicy = new("MediaRequestPolicy");

    /// <summary>
    /// When the account last opened "My requests": a request whose state changed after it is
    /// news on the avatar. Kept on the server so every device of the account agrees.
    /// </summary>
    public static readonly SettingKey<DateTimeOffset?> MediaRequestsSeenAt = new("MediaRequestsSeenAt");

    /// <summary>IANA id of the time zone the user lives in, as their last client reported it.</summary>
    public static readonly SettingKey<string> TimeZone = new("TimeZone");
}
