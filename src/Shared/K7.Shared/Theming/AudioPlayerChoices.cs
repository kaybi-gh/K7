using K7.Shared.Enums;

namespace K7.Shared.Theming;

/// <summary>Where the parts of the full screen music player stand.</summary>
public enum AudioLayoutChoice
{
    Side,
    CenteredBelow,
    CenteredAbove
}

/// <summary>Shape of the cover, and whether the progress goes around it.</summary>
public enum AudioCoverChoice
{
    Square,
    Round,
    Ring
}

/// <summary>How the progress is drawn, in a line or around the cover.</summary>
public enum AudioProgressChoice
{
    WaveLines,
    WaveSolid,
    Bar
}

/// <summary>
/// The choices the settings of the music player offer, over the values that are stored. Some of the
/// stored values only make sense together (a ring needs a round cover, a wave style needs a wave,
/// a title moves in the centered layout only): here every choice goes with every other one, so
/// no setting hides or locks another.
/// </summary>
public static class AudioPlayerChoices
{
    public static AudioLayoutChoice Layout(AppearanceSettingsDto settings) =>
        settings.AudioLayout == AudioPlayerLayout.Side ? AudioLayoutChoice.Side
        : settings.AudioTitle == AudioTitlePosition.Above ? AudioLayoutChoice.CenteredAbove
        : AudioLayoutChoice.CenteredBelow;

    public static AudioCoverChoice Cover(AppearanceSettingsDto settings) =>
        IsRing(settings) ? AudioCoverChoice.Ring
        : settings.AudioArtwork == AudioArtworkShape.Round ? AudioCoverChoice.Round
        : AudioCoverChoice.Square;

    public static AudioProgressChoice Progress(AppearanceSettingsDto settings) =>
        settings.AudioSeek is AudioSeekStyle.Bar or AudioSeekStyle.PlainRing ? AudioProgressChoice.Bar
        : settings.AudioWaveform == AudioWaveformStyle.Solid ? AudioProgressChoice.WaveSolid
        : AudioProgressChoice.WaveLines;

    /// <summary>The progress shows as a ring around the cover, with the waveform or plain.</summary>
    public static bool IsRing(AppearanceSettingsDto settings) =>
        settings.AudioSeek is AudioSeekStyle.Ring or AudioSeekStyle.PlainRing;

    public static void SetLayout(AppearanceSettingsDto settings, AudioLayoutChoice choice)
    {
        settings.AudioLayout = choice == AudioLayoutChoice.Side ? AudioPlayerLayout.Side : AudioPlayerLayout.Centered;
        settings.AudioTitle = choice == AudioLayoutChoice.CenteredAbove ? AudioTitlePosition.Above : AudioTitlePosition.Below;
    }

    public static void SetCover(AppearanceSettingsDto settings, AudioCoverChoice choice)
    {
        var bar = Progress(settings) == AudioProgressChoice.Bar;
        settings.AudioArtwork = choice == AudioCoverChoice.Square ? AudioArtworkShape.Square : AudioArtworkShape.Round;
        settings.AudioSeek = Seek(choice == AudioCoverChoice.Ring, bar);
    }

    public static void SetProgress(AppearanceSettingsDto settings, AudioProgressChoice choice)
    {
        settings.AudioSeek = Seek(IsRing(settings), choice == AudioProgressChoice.Bar);
        settings.AudioWaveform = choice == AudioProgressChoice.WaveSolid ? AudioWaveformStyle.Solid : AudioWaveformStyle.Lines;
    }

    private static AudioSeekStyle Seek(bool ring, bool bar) => (ring, bar) switch
    {
        (true, true) => AudioSeekStyle.PlainRing,
        (true, false) => AudioSeekStyle.Ring,
        (false, true) => AudioSeekStyle.Bar,
        _ => AudioSeekStyle.Waveform
    };
}
