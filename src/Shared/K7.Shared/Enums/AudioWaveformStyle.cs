namespace K7.Shared.Enums;

/// <summary>
/// How the full screen music player draws the waveform, as a bar or as a ring. Stored in
/// preferences: only add values at the end.
/// </summary>
public enum AudioWaveformStyle
{
    /// <summary>Separate lines. The default.</summary>
    Lines,

    /// <summary>One filled shape.</summary>
    Solid
}
