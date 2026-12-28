using System.Text.RegularExpressions;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities;
using K7.Shared.Theming;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PlayerAccentCssTests
{
    private const string Gold = "#d9b060";

    [Test]
    public void VideoProgress_ShouldBeALightTintOfTheMedia()
    {
        PlayerAccentCss.VideoProgress("0,0,0", Gold, useTheme: false).Should().Be("#949494");
        ThemeColorMath.ContrastRatio(PlayerAccentCss.VideoProgress("120,10,10", Gold, useTheme: false), "#0a0a0a")
            .Should().BeGreaterThan(PlayerAccentCss.ThemeContrast);
    }

    [TestCase("120,10,10", true)]
    [TestCase(null, false)]
    public void VideoProgress_ShouldTakeTheTheme_WhenAskedOrWithoutAMediaColor(string? color, bool useTheme)
    {
        PlayerAccentCss.VideoProgress(color, Gold, useTheme).Should().Be(Gold);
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
        var style = PlayerAccentCss.Style(cover, Gold, useTheme: false);

        ThemeColorMath.ContrastRatio(Read(style, "--player-accent"), Read(style, "--player-on-accent"))
            .Should().BeGreaterThanOrEqualTo(PlayerAccentCss.CoverContrast);
    }

    [Test]
    public void Style_ShouldKeepTheCoverColor_WhenItIsLightEnough()
    {
        var style = PlayerAccentCss.Style("240,180,60", Gold, useTheme: false);

        Read(style, "--player-accent").Should().Be("#f0b43c");
        style.Should().Contain("--dominant-color: 240,180,60;");
    }

    [Test]
    public void Style_ShouldKeepTheRawCoverColorAsItsSource()
    {
        Read(PlayerAccentCss.Style("20,30,90", Gold, useTheme: false), "--player-accent-source").Should().Be("#141e5a");
    }

    [TestCase("20,30,90", true)]
    [TestCase(null, false)]
    [TestCase("nope", false)]
    [TestCase("#zzzzzz", false)]
    public void Style_ShouldTakeTheAccentOfTheTheme_WhenPickedOrWithoutACoverColor(string? cover, bool useTheme)
    {
        var style = PlayerAccentCss.Style(cover, Gold, useTheme);

        Read(style, "--player-accent").Should().Be(Gold);
        style.Should().Contain("--player-on-accent: var(--color-text-on-accent);");
    }

    [Test]
    public void Style_ShouldKeepADarkThemeAccentReadable()
    {
        var style = PlayerAccentCss.Style(null, "#101a40", useTheme: true);
        var accent = Read(style, "--player-accent");

        ThemeColorMath.ContrastRatio(accent, "#0a0a0a").Should().BeGreaterThanOrEqualTo(PlayerAccentCss.ThemeContrast);
        ThemeColorMath.ContrastRatio(accent, Read(style, "--player-on-accent")).Should().BeGreaterThanOrEqualTo(4.5);
    }

    private static string Read(string style, string variable) =>
        Regex.Match(style, $"{variable}: (#[0-9a-f]{{6}});").Groups[1].Value;
}
