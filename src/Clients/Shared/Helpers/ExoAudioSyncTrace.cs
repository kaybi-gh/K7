using System.Globalization;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Text of the ExoPlayer audio output lines written to the client diagnostic log. The audio
/// output is the playback clock: video and subtitles follow it. These lines are what tells
/// an A/V offset on a bitstream output apart from a stream problem.
/// </summary>
public static class ExoAudioSyncTrace
{
    public static string AudioTrack(
        bool initialized,
        int encoding,
        int sampleRate,
        int channelConfig,
        bool tunneling,
        bool offload,
        int bufferSize) =>
        "AudioTrack "
        + (initialized ? "init" : "release")
        + " enc="
        + EncodingName(encoding)
        + " rate="
        + Number(sampleRate)
        + " ch=0x"
        + channelConfig.ToString("x", CultureInfo.InvariantCulture)
        + " tunnel="
        + (tunneling ? "on" : "off")
        + " offload="
        + (offload ? "on" : "off")
        + " buf="
        + Number(bufferSize);

    public static string Underrun(int bufferSize, long bufferSizeMs, long elapsedSinceLastFeedMs, long positionMs) =>
        "AudioUnderrun buf="
        + Number(bufferSize)
        + " bufMs="
        + Number(bufferSizeMs)
        + " sinceFeedMs="
        + Number(elapsedSinceLastFeedMs)
        + " pos="
        + Number(positionMs);

    /// <summary>
    /// <paramref name="startLagMs"/> is the wall-clock time between the output starting to
    /// play and the player hearing about it.
    /// </summary>
    public static string PositionAdvancing(long positionMs, long startLagMs) =>
        "AudioPosition advancing pos=" + Number(positionMs) + " startLagMs=" + Number(startLagMs);

    public static string Discontinuity(int reason, long oldPositionMs, long newPositionMs) =>
        "Discontinuity reason="
        + DiscontinuityName(reason)
        + " from="
        + Number(oldPositionMs)
        + " to="
        + Number(newPositionMs);

    public static string Error(string kind, string? type, string? message) =>
        kind + " " + (type ?? "") + " " + (message ?? "");

    public static string InputFormat(string? mime, int channels, int sampleRate, string? language) =>
        "AudioInput mime="
        + (mime ?? "")
        + " ch="
        + Number(channels)
        + " rate="
        + Number(sampleRate)
        + " lang="
        + (language ?? "");

    /// <summary>android.media.AudioFormat ENCODING_* values.</summary>
    public static string EncodingName(int encoding)
    {
        var name = encoding switch
        {
            2 => "PCM_16",
            3 => "PCM_8",
            4 => "PCM_FLOAT",
            5 => "AC3",
            6 => "E_AC3",
            7 => "DTS",
            8 => "DTS_HD",
            10 => "AAC_LC",
            14 => "TRUEHD",
            17 => "AC4",
            18 => "E_AC3_JOC",
            19 => "TRUEHD_JOC",
            21 => "PCM_24",
            22 => "PCM_32",
            29 => "DTS_HD_MA",
            30 => "DTS_UHD_P2",
            _ => "ENC"
        };
        return name + "(" + Number(encoding) + ")";
    }

    /// <summary>androidx.media3.common.Player DISCONTINUITY_REASON_* values.</summary>
    public static string DiscontinuityName(int reason) =>
        reason switch
        {
            0 => "auto",
            1 => "seek",
            2 => "seekAdjust",
            3 => "skip",
            4 => "remove",
            5 => "internal",
            6 => "silenceSkip",
            _ => Number(reason)
        };

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
