using K7.Server.Infrastructure.MediaProcessing.MetadataProvider.Tvdb;

namespace K7.Server.Application.UnitTests.Features.Metadata.Tvdb;

[TestFixture]
public class TvdbArtworkRankingTests
{
    [Test]
    public void PickBest_ShouldPreferABackdropWithoutText_WhenATextedOneIsInTheLanguage()
    {
        var picked = TvdbArtworkRanking.PickBest([
            Artwork("texted", TvdbArtworkTypes.Series.Background, 1920, 100, "fra"),
            Artwork("plain", TvdbArtworkTypes.Series.Background, 1920, 10)],
            TvdbArtworkTypes.Series.Background, "fra");

        picked!.Image.Should().Be("plain");
    }

    [Test]
    public void PickBest_ShouldPreferThe4KBackdrop_WhenASmallerOneHasABetterScore()
    {
        var picked = TvdbArtworkRanking.PickBest([
            Artwork("small", TvdbArtworkTypes.Series.Background, 1280, 500),
            Artwork("hd", TvdbArtworkTypes.Series.Background, 1920, 300),
            Artwork("4k", TvdbArtworkTypes.Series.Background, 3840, 5)],
            TvdbArtworkTypes.Series.Background, "eng");

        picked!.Image.Should().Be("4k");
    }

    [Test]
    public void PickBest_ShouldPreferTheBestScore_WhenSizesAreAlike()
    {
        var picked = TvdbArtworkRanking.PickBest([
            Artwork("low", TvdbArtworkTypes.Series.Background, 3840, 5),
            Artwork("high", TvdbArtworkTypes.Series.Background, 3840, 50)],
            TvdbArtworkTypes.Series.Background, "eng");

        picked!.Image.Should().Be("high");
    }

    [Test]
    public void PickBest_ShouldPreferTheLanguageThenEnglish_WhenPickingAPoster()
    {
        var english = Artwork("en", TvdbArtworkTypes.Season.Poster, 1000, 10, "eng");
        var japanese = Artwork("ja", TvdbArtworkTypes.Season.Poster, 2000, 90, "jpn");
        var french = Artwork("fr", TvdbArtworkTypes.Season.Poster, 680, 1, "fra");

        TvdbArtworkRanking.PickBest([english, japanese, french], TvdbArtworkTypes.Season.Poster, "fra")!
            .Image.Should().Be("fr");
        TvdbArtworkRanking.PickBest([japanese, english], TvdbArtworkTypes.Season.Poster, "fra")!
            .Image.Should().Be("en");
    }

    private static TvdbArtwork Artwork(string image, int type, long width, double score, string? language = null) => new()
    {
        Image = image,
        Type = type,
        Width = width,
        Height = width,
        Score = score,
        Language = language
    };
}
