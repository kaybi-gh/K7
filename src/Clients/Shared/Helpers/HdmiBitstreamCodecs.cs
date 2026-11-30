namespace K7.Clients.Shared.Helpers;

/// <summary>
/// TrueHD and DTS-HD are often HDMI bitstream formats with no MediaCodec decoder.
/// The Android probe may add only these names. It must not drop codecs the decoder list already has.
/// </summary>
public static class HdmiBitstreamCodecs
{
    public const string TrueHd = "truehd";
    public const string Dts = "dts";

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
                    set.Add(Canonical(codec));
            }
        }

        return [.. set];
    }

    public static bool IsGapCodec(string? codec) =>
        codec is not null
        && (codec.Equals(TrueHd, StringComparison.OrdinalIgnoreCase)
            || codec.Equals(Dts, StringComparison.OrdinalIgnoreCase));

    private static string Canonical(string codec) =>
        codec.Equals(TrueHd, StringComparison.OrdinalIgnoreCase) ? TrueHd : Dts;
}
