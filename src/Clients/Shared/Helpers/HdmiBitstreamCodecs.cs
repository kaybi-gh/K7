namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Dolby and DTS are often HDMI bitstream formats with no MediaCodec decoder (Shield).
/// The Android probe may add only these names. It must not drop codecs the decoder list already has.
/// </summary>
public static class HdmiBitstreamCodecs
{
    public const string Ac3 = "ac3";
    public const string Eac3 = "eac3";
    public const string TrueHd = "truehd";
    public const string Dts = "dts";

    private static readonly string[] GapCodecs = [Ac3, Eac3, TrueHd, Dts];

    public static string[] Union(IEnumerable<string>? decoded, IEnumerable<string>? bitstream)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (decoded is not null)
        {
            foreach (var codec in decoded)
            {
                if (!string.IsNullOrWhiteSpace(codec))
                    set.Add(codec);
            }
        }

        if (bitstream is not null)
        {
            foreach (var codec in bitstream)
            {
                if (IsGapCodec(codec))
                    set.Add(codec.ToLowerInvariant());
            }
        }

        return [.. set];
    }

    public static bool IsGapCodec(string? codec) =>
        codec is not null && GapCodecs.Contains(codec, StringComparer.OrdinalIgnoreCase);
}
