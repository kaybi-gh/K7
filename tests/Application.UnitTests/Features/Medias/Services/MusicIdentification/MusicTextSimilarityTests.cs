using K7.Server.Application.Features.Medias.Services.MusicIdentification;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicTextSimilarityTests
{
    [TestCase("Abbey Road", "abbey road")]
    [TestCase("Beyonce", "Beyoncé")]
    [TestCase("AC/DC", "ac dc")]
    [TestCase("The Beatles", "Beatles")]
    [TestCase("Simon & Garfunkel", "Simon and Garfunkel")]
    [TestCase("  Daft   Punk ", "daft punk")]
    public void Normalize_ShouldGiveSameKey_WhenOnlyCaseAccentsOrPunctuationDiffer(string left, string right)
    {
        MusicTextSimilarity.Normalize(left).Should().Be(MusicTextSimilarity.Normalize(right));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Normalize_ShouldReturnEmpty_WhenValueIsBlank(string? value)
    {
        MusicTextSimilarity.Normalize(value).Should().BeEmpty();
    }

    [TestCase("Fire Within (Deluxe Edition)", "fire within")]
    [TestCase("Random Access Memories [2013 Remaster]", "random access memories")]
    [TestCase("Breakfast in America CD2", "breakfast in america")]
    [TestCase("Thriller - Deluxe Edition", "thriller")]
    [TestCase("Get Lucky feat. Pharrell Williams", "get lucky")]
    public void NormalizeStripped_ShouldDropDecorations_WhenValueCarriesEditionOrFeaturing(string value, string expected)
    {
        MusicTextSimilarity.NormalizeStripped(value).Should().Be(expected);
    }

    [Test]
    public void NormalizeStripped_ShouldKeepValue_WhenStrippingWouldLeaveNothing()
    {
        MusicTextSimilarity.NormalizeStripped("(What's the Story) Morning Glory?").Should().NotBeEmpty();
        MusicTextSimilarity.NormalizeStripped("[Untitled]").Should().Be("untitled");
    }

    [Test]
    public void Similarity_ShouldBeOne_WhenNormalizedValuesAreEqual()
    {
        MusicTextSimilarity.Similarity("Abbey Road", "ABBEY ROAD!").Should().Be(1);
    }

    [Test]
    public void Similarity_ShouldBeHigh_WhenOnlyEditionDiffers()
    {
        MusicTextSimilarity.Similarity("Fire Within", "Fire Within (Deluxe Edition)").Should().Be(0.95);
    }

    [Test]
    public void Similarity_ShouldStayHigh_WhenValueHasTypo()
    {
        MusicTextSimilarity.Similarity("Random Acces Memories", "Random Access Memories")
            .Should().BeGreaterThan(0.9);
    }

    [Test]
    public void Similarity_ShouldBeLow_WhenValuesAreUnrelated()
    {
        MusicTextSimilarity.Similarity("Abbey Road", "Thriller").Should().BeLessThan(0.4);
    }

    [TestCase(null, "Abbey Road")]
    [TestCase("Abbey Road", null)]
    [TestCase("", "")]
    public void Similarity_ShouldBeZero_WhenAValueIsMissing(string? left, string? right)
    {
        MusicTextSimilarity.Similarity(left, right).Should().Be(0);
    }

    [Test]
    public void Similarity_ShouldBeSymmetric_WhenArgumentsAreSwapped()
    {
        var forward = MusicTextSimilarity.Similarity("Greatest Hits", "Greatest Hits II");
        var backward = MusicTextSimilarity.Similarity("Greatest Hits II", "Greatest Hits");

        forward.Should().Be(backward);
    }
}
