namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Sizes of a disk, in the unit that reads best. The unit is a key of the caller's texts.</summary>
public static class DiskSpaceFormatter
{
    private const double Mb = 1024d * 1024;
    private const double Gb = Mb * 1024;
    private const double Tb = Gb * 1024;

    public readonly record struct Amount(string Text, string UnitKey);

    public static Amount FromBytes(long bytes) => Math.Max(0, bytes) switch
    {
        // Rounded, 1023.6 GB would read "1024 GB".
        >= (long)(Gb * 1023.5) => new Amount((bytes / Tb).ToString("0.#"), "DiskUnitTb"),
        >= (long)(Mb * 1023.5) => new Amount((bytes / Gb).ToString(bytes >= Gb * 100 ? "0" : "0.#"), "DiskUnitGb"),
        var small => new Amount(Math.Ceiling(small / Mb).ToString("0"), "DiskUnitMb")
    };

    public static DiskSpaceLevel LevelOf(long freeBytes, long totalBytes) =>
        (totalBytes > 0 ? freeBytes * 100d / totalBytes : 0) switch
        {
            <= 10 => DiskSpaceLevel.Critical,
            <= 20 => DiskSpaceLevel.Low,
            _ => DiskSpaceLevel.Fine
        };
}

public enum DiskSpaceLevel
{
    Fine,
    Low,
    Critical
}
