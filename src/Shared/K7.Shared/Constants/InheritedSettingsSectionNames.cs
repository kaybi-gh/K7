namespace K7.Shared.Constants;

/// <summary>
/// Groups of settings an account inherits from the server one setting at a time, as they are
/// named in the API (<c>/api/users/me/preferences/{section}</c>).
/// </summary>
public static class InheritedSettingsSectionNames
{
    public const string VideoPlayer = "video-player";
    public const string AudioPlayer = "audio-player";
    public const string VideoPlaybackPolicy = "video-playback-policy";
    public const string AudioPlaybackPolicy = "audio-playback-policy";
    public const string TrackSelection = "track-selection";

    /// <summary>
    /// The interface settings (<see cref="InterfaceSettingNames"/>). They are saved by their own
    /// endpoints: this section only lists the choices and gives them back to the server.
    /// </summary>
    public const string Interface = "interface";
}
