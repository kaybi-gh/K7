using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using TMDbLib.Objects.General;

namespace K7.Server.Application.UnitTests.Features.Metadata;

[TestFixture]
public class TmdbImageRankingTests
{
    [Test]
    public void PickBackdrop_ShouldPreferThe4K_WhenRatingsAreClose()
    {
        var picked = TmdbImageRanking.PickBackdrop([
            Image("/hd.jpg", 1920, 1080, 5.8, 12),
            Image("/4k.jpg", 3840, 2160, 5.5, 8)]);

        picked!.FilePath.Should().Be("/4k.jpg");
    }

    [Test]
    public void PickBackdrop_ShouldPreferTheBestRated_WhenTheGapIsClear()
    {
        var picked = TmdbImageRanking.PickBackdrop([
            Image("/4k.jpg", 3840, 2160, 5.2, 4),
            Image("/hd.jpg", 1920, 1080, 7.5, 30)]);

        picked!.FilePath.Should().Be("/hd.jpg");
    }

    [Test]
    public void PickBackdrop_ShouldIgnoreASingleHighVote_WhenAnotherHasMany()
    {
        var picked = TmdbImageRanking.PickBackdrop([
            Image("/one-vote.jpg", 3840, 2160, 10, 1),
            Image("/many-votes.jpg", 3840, 2160, 7, 50)]);

        picked!.FilePath.Should().Be("/many-votes.jpg");
    }

    [Test]
    public void PickBackdrop_ShouldPreferALargeEnoughPicture_WhenASmallOneIsBetterRated()
    {
        var picked = TmdbImageRanking.PickBackdrop([
            Image("/small.jpg", 1280, 720, 8, 40),
            Image("/hd.jpg", 1920, 1080, 5.3, 2)]);

        picked!.FilePath.Should().Be("/hd.jpg");
    }

    [Test]
    public void PickBackdrop_ShouldPreferNoText_WhenATextedOneIsBetterRated()
    {
        var picked = TmdbImageRanking.PickBackdrop([
            Image("/texted.jpg", 3840, 2160, 8, 40, "en"),
            Image("/plain.jpg", 1920, 1080, 5, 1)]);

        picked!.FilePath.Should().Be("/plain.jpg");
    }

    [Test]
    public void PickLocalized_ShouldPreferTheLanguage_WhenAnotherIsBetterRated()
    {
        var picked = TmdbImageRanking.PickLocalized([
            Image("/en.jpg", 2000, 3000, 8, 40, "en"),
            Image("/fr.jpg", 1000, 1500, 5, 1, "fr")], MetadataPictureType.Poster, "fr");

        picked!.FilePath.Should().Be("/fr.jpg");
    }

    [Test]
    public void PickLocalized_ShouldReturnNull_WhenThereIsNoPicture()
    {
        TmdbImageRanking.PickLocalized(null, MetadataPictureType.Logo, "fr").Should().BeNull();
    }

    private static ImageData Image(string path, int width, int height, double rating, int votes, string? language = null) => new()
    {
        FilePath = path,
        Width = width,
        Height = height,
        VoteAverage = rating,
        VoteCount = votes,
        Iso_639_1 = language
    };
}
