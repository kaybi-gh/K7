using K7.Server.Domain.Enums;
using TMDbLib.Objects.General;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Order of the pictures TMDb offers for one title: large enough first, then the best rated,
/// where a very large picture gets a head start, then the largest. The language comes before all of it when K7 picks a picture on its own.
/// </summary>
internal static class TmdbImageRanking
{
    /// <summary>A picture starts from this rating and leaves it as votes come in.</summary>
    private const double NeutralRating = 5;

    /// <summary>Votes it takes for the rating to weigh as much as the neutral one.</summary>
    private const int NeutralVotes = 10;

    public static ImageData? PickBackdrop(IEnumerable<ImageData>? images) =>
        images?
            .Where(HasFile)
            .OrderByDescending(image => image.Iso_639_1 is null)
            .ThenByQuality(MetadataPictureType.Backdrop)
            .FirstOrDefault();

    public static ImageData? PickLocalized(IEnumerable<ImageData>? images, MetadataPictureType type, string language) =>
        images?
            .Where(HasFile)
            .OrderByDescending(image => image.Iso_639_1 == language)
            .ThenByDescending(image => image.Iso_639_1 == "en")
            .ThenByQuality(type)
            .FirstOrDefault();

    public static IEnumerable<ImageData> OrderByQuality(this IEnumerable<ImageData> images, MetadataPictureType type) =>
        images.OrderBy(_ => 0).ThenByQuality(type);

    /// <summary>A 10 given by one person must not beat a 7 given by fifty.</summary>
    internal static double WeightedRating(ImageData image) =>
        ((image.VoteAverage * image.VoteCount) + (NeutralRating * NeutralVotes)) / (image.VoteCount + NeutralVotes);

    private static IOrderedEnumerable<ImageData> ThenByQuality(
        this IOrderedEnumerable<ImageData> images,
        MetadataPictureType type) =>
        images
            .ThenByDescending(image => image.Width >= MinWidth(type))
            .ThenByDescending(image => WeightedRating(image) + SizeBonus(image, type))
            .ThenByDescending(image => (long)image.Width * image.Height);

    /// <summary>
    /// In points of rating. A backdrop fills the screen, so on a dense one its size shows more than a
    /// small gap in the votes. Posters are shown small, and logos are often drawings.
    /// </summary>
    private static double SizeBonus(ImageData image, MetadataPictureType type) => (type, image.Width) switch
    {
        (MetadataPictureType.Backdrop, >= 3840) => 0.5,
        (MetadataPictureType.Backdrop, >= 2560) => 0.25,
        (MetadataPictureType.Poster, >= 2000) => 0.1,
        _ => 0
    };

    private static bool HasFile(ImageData image) => !string.IsNullOrEmpty(image.FilePath);

    private static int MinWidth(MetadataPictureType type) => type switch
    {
        MetadataPictureType.Backdrop => 1920,
        MetadataPictureType.Still => 1280,
        MetadataPictureType.Poster => 1000,
        MetadataPictureType.Logo => 500,
        _ => 0
    };
}
