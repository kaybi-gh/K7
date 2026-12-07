using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class TmdbExternalCatalogProviderTests
{
    [TestCase("Self")]
    [TestCase("self")]
    [TestCase("Self - Guest")]
    [TestCase("Self (archive footage)")]
    [TestCase("Himself")]
    [TestCase("Herself - Host")]
    [TestCase("Themselves")]
    [TestCase(" Self")]
    [TestCase("")]
    [TestCase(null)]
    public void IsAppearanceAsSelf_ShouldBeTrue_WhenThePersonOnlyVisitsTheShow(string? character) =>
        TmdbExternalCatalogProvider.IsAppearanceAsSelf(character).Should().BeTrue();

    [TestCase("Walter White")]
    [TestCase("Selfridge")]
    [TestCase("Selma")]
    [TestCase("Mr. Self")]
    [TestCase("Bryan Cranston (voice)")]
    public void IsAppearanceAsSelf_ShouldBeFalse_WhenThePersonPlaysAPart(string character) =>
        TmdbExternalCatalogProvider.IsAppearanceAsSelf(character).Should().BeFalse();
}
