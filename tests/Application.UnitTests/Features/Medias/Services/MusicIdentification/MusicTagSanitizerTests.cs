using K7.Server.Application.Features.Medias.Services.MusicIdentification;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicTagSanitizerTests
{
    [TestCase("Unknown Album")]
    [TestCase("unknown")]
    [TestCase("Untitled")]
    [TestCase("Artiste inconnu")]
    [TestCase("Sans titre")]
    [TestCase("N/A")]
    [TestCase("No Title")]
    [TestCase("Track 01")]
    [TestCase("Piste 3")]
    [TestCase("Audio Track 12")]
    [TestCase("www.some-ripper.com")]
    [TestCase("Ripped by music-site.net")]
    [TestCase("???")]
    [TestCase("   ")]
    [TestCase(null)]
    public void CleanAlbum_ShouldReturnNull_WhenValueIsPlaceholder(string? value)
    {
        MusicTagSanitizer.CleanAlbum(value).Should().BeNull();
        MusicTagSanitizer.IsJunk(value).Should().BeTrue();
    }

    [TestCase("Abbey Road", "Abbey Road")]
    [TestCase("  Discovery  ", "Discovery")]
    [TestCase("1979", "1979")]
    [TestCase("The Unknown Soldier", "The Unknown Soldier")]
    [TestCase("Track Record", "Track Record")]
    [TestCase("Untitled Unmastered", "Untitled Unmastered")]
    public void CleanTitle_ShouldKeepTrimmedValue_WhenValueIsReal(string value, string expected)
    {
        MusicTagSanitizer.CleanTitle(value).Should().Be(expected);
        MusicTagSanitizer.IsJunk(value).Should().BeFalse();
    }

    [Test]
    public void CleanArtist_ShouldKeepVariousArtists_WhenUsedAsCompilationArtist()
    {
        MusicTagSanitizer.CleanArtist("Various Artists").Should().Be("Various Artists");
    }
}
