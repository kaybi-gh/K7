using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class CardTonesTests
{
    [TestCase("#FFFFFF")]
    [TestCase("#FFE600")]
    [TestCase("#00FF80")]
    [TestCase("#781E1E")]
    public void Cover_ShouldKeepLightTextReadable_WhateverTheColor(string color) =>
        Contrast(CardTones.Cover(color), "#F3ECDE").Should().BeGreaterThan(7);

    [TestCase("#4C2D19")]
    [TestCase("#1E3751")]
    [TestCase("#EEEEEE")]
    [TestCase("#FF0000")]
    public void Icon_ShouldStandOutOnItsTile(string color) =>
        Contrast(CardTones.Tile(color), CardTones.Icon(color)).Should().BeGreaterThan(4.5);

    [TestCase("#FFFFFF")]
    [TestCase("#781E1E")]
    [TestCase("#1E3751")]
    public void CoverTile_ShouldShowOnTheCard_AndItsIconOnIt(string color)
    {
        Contrast(CardTones.CoverTile(color), CardTones.Cover(color)).Should().BeGreaterThan(1.4);
        Contrast(CardTones.CoverTile(color), "#F3ECDE").Should().BeGreaterThan(3);
    }

    [Test]
    public void Tones_ShouldLeaveAThemeColorAlone() =>
        CardTones.Cover("var(--color-accent)").Should().Be("var(--color-accent)");

    private static double Contrast(string first, string second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        var channels = new[] { 1, 3, 5 }
            .Select(start => Convert.ToInt32(hex.Substring(start, 2), 16) / 255d)
            .Select(value => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4))
            .ToArray();
        return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
    }
}
