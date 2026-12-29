using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[SetCulture("en-US")]
public class DiskSpaceFormatterTests
{
    private const long Mb = 1024L * 1024;
    private const long Gb = Mb * 1024;

    [TestCase(0, "0", "DiskUnitMb")]
    [TestCase(200_000, "1", "DiskUnitMb")]
    [TestCase(300 * Mb, "300", "DiskUnitMb")]
    [TestCase(Gb, "1", "DiskUnitGb")]
    [TestCase(42 * Gb / 10, "4.2", "DiskUnitGb")]
    [TestCase(9114 * Gb / 10, "911", "DiskUnitGb")]
    [TestCase(1024 * Gb - 1, "1", "DiskUnitTb")]
    [TestCase(7 * 1024 * Gb, "7", "DiskUnitTb")]
    public void FromBytes_ShouldPickTheUnitThatReadsBest(long bytes, string text, string unitKey)
    {
        DiskSpaceFormatter.FromBytes(bytes).Should().Be(new DiskSpaceFormatter.Amount(text, unitKey));
    }

    [TestCase(21, DiskSpaceLevel.Fine)]
    [TestCase(20, DiskSpaceLevel.Low)]
    [TestCase(10, DiskSpaceLevel.Critical)]
    [TestCase(0, DiskSpaceLevel.Critical)]
    public void LevelOf_ShouldStepAtTwentyThenTenPercentFree(long free, DiskSpaceLevel expected)
    {
        DiskSpaceFormatter.LevelOf(free, 100).Should().Be(expected);
    }
}
