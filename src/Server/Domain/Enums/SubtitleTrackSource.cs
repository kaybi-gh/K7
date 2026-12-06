namespace K7.Server.Domain.Enums;

/// <summary>
/// Where the content of a subtitle track is read from.
/// </summary>
public enum SubtitleTrackSource
{
    /// <summary>A stream of the video container.</summary>
    Embedded = 0,

    /// <summary>A subtitle file next to the video in the library folder. Never written by K7.</summary>
    Sidecar = 1
}
