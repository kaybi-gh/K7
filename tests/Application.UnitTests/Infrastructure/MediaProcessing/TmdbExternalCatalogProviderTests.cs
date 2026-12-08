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

    [TestCase("fr", "FR", "US")]
    [TestCase("fr-CA", "CA", "US")]
    [TestCase("pt-BR", "BR", "US")]
    [TestCase("ja", "JP", "US")]
    [TestCase("ko", "KR", "US")]
    [TestCase("sv", "SE", "US")]
    [TestCase("zh-TW", "TW", "US")]
    public void Countries_ShouldNameTheCountryOfALanguage_ThenTheUnitedStates(string language, params string[] expected) =>
        TmdbExternalCatalogProvider.Countries(language).Should().Equal(expected);

    [TestCase("en")]
    [TestCase("en-US")]
    public void Countries_ShouldNameTheUnitedStatesOnce_ForEnglish(string language) =>
        TmdbExternalCatalogProvider.Countries(language).Should().Equal("US");
}
