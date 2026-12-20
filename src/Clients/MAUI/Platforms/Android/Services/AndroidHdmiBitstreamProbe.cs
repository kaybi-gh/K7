using Android.Media;
using K7.Clients.Shared.Helpers;
using System.Runtime.Versioning;

namespace K7.Clients.MAUI.Platforms.Android.Services;

/// <summary>
/// Asks Android whether AC3, EAC3, TrueHD or DTS-HD can play as HDMI bitstream.
/// MediaCodec often has no decoder for those, so the capability list would otherwise omit them.
/// </summary>
internal static class AndroidHdmiBitstreamProbe
{
    // AudioFormat.CHANNEL_OUT_5POINT1 and CHANNEL_OUT_7POINT1_SURROUND.
    private static readonly ChannelOut[] ChannelMasks =
    [
        ChannelOut.Stereo,
        (ChannelOut)0xFC,
        (ChannelOut)0x18FC
    ];

    public static IReadOnlyList<string> SupportedCodecs()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
            return [];

        try
        {
            using var attributes = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Media)!
                .SetContentType(AudioContentType.Movie)!
                .Build();
            if (attributes is null)
                return [];

            var found = new List<string>(4);
            if (Supports(Encoding.Ac3, attributes))
                found.Add(HdmiBitstreamCodecs.Ac3);
            if (Supports(Encoding.EAc3, attributes))
                found.Add(HdmiBitstreamCodecs.Eac3);
            if (Supports(Encoding.DolbyTruehd, attributes))
                found.Add(HdmiBitstreamCodecs.TrueHd);
            if (Supports(Encoding.DtsHd, attributes) || SupportsDtsHdMa(attributes))
                found.Add(HdmiBitstreamCodecs.Dts);
            return found;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[K7-Codec] HDMI bitstream probe failed: {ex}");
            return [];
        }
    }

    private static bool SupportsDtsHdMa(AudioAttributes attributes)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(34))
            return false;

        return Supports(Encoding.DtsHdMa, attributes);
    }

    private static bool Supports(Encoding encoding, AudioAttributes attributes)
    {
        foreach (var mask in ChannelMasks)
        {
            using var format = new AudioFormat.Builder()
                .SetChannelMask(mask)!
                .SetEncoding(encoding)!
                .SetSampleRate(48_000)!
                .Build();
            if (format is not null && DirectPlaybackSupported(format, attributes))
                return true;
        }

        return false;
    }

    private static bool DirectPlaybackSupported(AudioFormat format, AudioAttributes attributes)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            return BitstreamSupported(format, attributes);

        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
            return false;

        return LegacyDirectSupported(format, attributes);
    }

    [SupportedOSPlatform("android33.0")]
    private static bool BitstreamSupported(AudioFormat format, AudioAttributes attributes)
    {
        var support = (DirectPlaybackSupport)AudioManager.GetDirectPlaybackSupport(format, attributes);
        return support.HasFlag(DirectPlaybackSupport.BitstreamSupported);
    }

    [SupportedOSPlatform("android29.0")]
    [UnsupportedOSPlatform("android33.0")]
    private static bool LegacyDirectSupported(AudioFormat format, AudioAttributes attributes) =>
        AudioTrack.IsDirectPlaybackSupported(format, attributes);
}
