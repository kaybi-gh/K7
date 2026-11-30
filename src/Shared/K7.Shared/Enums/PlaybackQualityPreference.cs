namespace K7.Shared.Enums;

/// <summary>
/// Quality used when playback starts. Original and Auto need no ladder height.
/// Named values are encode rungs and match that rung height in pixels.
/// </summary>
public enum PlaybackQualityPreference
{
    Original = 0,
    Auto = 1,
    P144 = 144,
    P240 = 240,
    P360 = 360,
    P480 = 480,
    P720 = 720,
    P1080 = 1080,
    P1440 = 1440,
    P2160 = 2160,
    P4320 = 4320
}
