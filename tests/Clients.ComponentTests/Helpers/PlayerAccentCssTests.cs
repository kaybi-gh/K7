using System.Text.RegularExpressions;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PlayerAccentCssTests
{
    private const string Gold = "#d9b060";

    [TestCase("120,10,10")]
    [TestCase("20,30,90")]
    [TestCase("60,90,40")]
    public void VideoProgress_ShouldKeepTheHueOfTheMedia(string media)
    {
        var color = PlayerAccentCss.VideoProgress(media, Gold, PlayerAccent.Auto);
        var channels = new[] { 1, 3, 5 }.Select(i => Convert.ToInt32(color.Substring(i, 2), 16)).ToArray();
        var source = media.Split(',').Select(int.Parse).ToArray();

        Array.IndexOf(channels, channels.Max()).Should().Be(Array.IndexOf(source, source.Max()));
        (channels.Max() - channels.Min()).Should().BeGreaterThan(60, "a tint close to white says nothing of the picture");
        ThemeColorMath.ContrastRatio(color, "#0a0a0a").Should().BeGreaterThan(PlayerAccentCss.ThemeContrast);
    }

    [TestCase("150,30,35", "#ea979b")]
    [TestCase("30,60,130", "#9ab1e8")]
    public void Style_ShouldSoftenTheColorOfTheCover(string cover, string expected)
    {
        Read(PlayerAccentCss.Style(cover, Gold, PlayerAccent.Auto), "--player-accent").Should().Be(expected);
    }

    [Test]
    public void VideoProgress_ShouldStayDiscreet_WhenTheMediaIsAlmostGrey()
    {
        var color = PlayerAccentCss.VideoProgress("110,90,97", Gold, PlayerAccent.Auto);
        var channels = new[] { 1, 3, 5 }.Select(i => Convert.ToInt32(color.Substring(i, 2), 16)).ToArray();

        Array.IndexOf(channels, channels.Max()).Should().Be(0);
        (channels.Max() - channels.Min()).Should().BeInRange(15, 50);
    }

    [Test]
    public void VideoProgress_ShouldStayGrey_WhenTheMediaHasNoHue()
    {
        var color = PlayerAccentCss.VideoProgress("40,40,40", Gold, PlayerAccent.Auto);

        color[1..3].Should().Be(color[3..5]).And.Be(color[5..7]);
    }

    [TestCase("#000000", ThemeColorMath.LightInk)]
    [TestCase("#FFFFFF", ThemeColorMath.DarkInk)]
    public void Style_ShouldTakeThePickedColorAsItIs(string picked, string ink)
    {
        var style = PlayerAccentCss.Style("20,30,90", Gold, PlayerAccent.Custom, picked);

        Read(style, "--player-accent").Should().Be(picked.ToLowerInvariant());
        Read(style, "--player-on-accent").Should().Be(ink);
        PlayerAccentCss.VideoProgress("20,30,90", Gold, PlayerAccent.Custom, picked).Should().Be(picked.ToLowerInvariant());
    }

    [TestCase("20,30,90", PlayerAccent.Auto, null)]
    [TestCase(null, PlayerAccent.Theme, null)]
    [TestCase(null, PlayerAccent.Custom, "#ffffff")]
    public void Style_ShouldGiveTheIconsTheColorOfTheControls(string? cover, PlayerAccent accent, string? picked)
    {
        var style = PlayerAccentCss.Style(cover, Gold, accent, picked);

        Read(style, "--player-icon").Should().Be(Read(style, "--player-accent"));
    }

    [Test]
    public void Style_ShouldKeepTheIconsReadable_WhenThePickedColorIsBlack()
    {
        var style = PlayerAccentCss.Style(null, Gold, PlayerAccent.Custom, "#000000");

        Read(style, "--player-icon").Should().Be(PlayerAccentCss.LightIcon);
        Read(style, "--player-accent").Should().Be("#000000", "the play button and the bars keep the picked color");
    }

    [Test]
    public void Style_ShouldTakeTheTheme_WhenNoColorWasPicked()
    {
        Read(PlayerAccentCss.Style("20,30,90", Gold, PlayerAccent.Custom), "--player-accent").Should().Be(Gold);
    }

    [TestCase("120,10,10", true)]
    [TestCase(null, false)]
    public void VideoProgress_ShouldTakeTheTheme_WhenAskedOrWithoutAMediaColor(string? color, bool useTheme)
    {
        PlayerAccentCss.VideoProgress(color, Gold, useTheme ? PlayerAccent.Theme : PlayerAccent.Auto).Should().Be(Gold);
    }

    [Test]
    public void MediaColor_ShouldPreferTheBackdrop_AsThePageDoes()
    {
        var poster = new MetadataPictureDto { Id = Guid.NewGuid(), Type = MetadataPictureType.Poster, DominantColor = "1,2,3" };
        var backdrop = new MetadataPictureDto { Id = Guid.NewGuid(), Type = MetadataPictureType.Backdrop, DominantColor = "4,5,6" };

        PlayerAccentCss.MediaColor(new MovieDto { Id = Guid.NewGuid(), Pictures = [poster, backdrop] }).Should().Be("4,5,6");
        PlayerAccentCss.MediaColor(new MovieDto { Id = Guid.NewGuid(), Pictures = [poster, backdrop with { DominantColor = null }] }).Should().Be("1,2,3");
        PlayerAccentCss.MediaColor(null).Should().BeNull();
    }

    [TestCase("0,0,0")]
    [TestCase("106,88,94")]
    [TestCase("20,30,90")]
    [TestCase("229,9,20")]
    [TestCase("#101010")]
    public void Style_ShouldLightenTheCoverColor_WhenItIsTooDark(string cover)
    {
        var style = PlayerAccentCss.Style(cover, Gold, PlayerAccent.Auto);

        ThemeColorMath.ContrastRatio(Read(style, "--player-accent"), Read(style, "--player-on-accent"))
            .Should().BeGreaterThanOrEqualTo(PlayerAccentCss.CoverContrast);
    }

    [Test]
    public void Style_ShouldKeepTheCoverColor_WhenItIsLightEnough()
    {
        var style = PlayerAccentCss.Style("240,180,60", Gold, PlayerAccent.Auto);

        Read(style, "--player-accent").Should().Be(ThemeColorMath.Mix("#f0b43c", "#ffffff", 0.25), "it is only softened");
        style.Should().Contain("--dominant-color: 240,180,60;");
    }

    [TestCase("20,30,90", true)]
    [TestCase(null, false)]
    [TestCase("nope", false)]
    [TestCase("#zzzzzz", false)]
    public void Style_ShouldTakeTheAccentOfTheTheme_WhenPickedOrWithoutACoverColor(string? cover, bool useTheme)
    {
        var style = PlayerAccentCss.Style(cover, Gold, useTheme ? PlayerAccent.Theme : PlayerAccent.Auto);

        Read(style, "--player-accent").Should().Be(Gold);
        style.Should().Contain("--player-on-accent: var(--color-text-on-accent);");
    }

    [Test]
    public void Style_ShouldKeepADarkThemeAccentReadable()
    {
        var style = PlayerAccentCss.Style(null, "#101a40", PlayerAccent.Theme);
        var accent = Read(style, "--player-accent");

        ThemeColorMath.ContrastRatio(accent, "#0a0a0a").Should().BeGreaterThanOrEqualTo(PlayerAccentCss.ThemeContrast);
        ThemeColorMath.ContrastRatio(accent, Read(style, "--player-on-accent")).Should().BeGreaterThanOrEqualTo(4.5);
    }

    private static string Read(string style, string variable) =>
        Regex.Match(style, $"{variable}: (#[0-9a-f]{{6}});").Groups[1].Value;
}
