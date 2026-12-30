using K7.Server.Domain.Enums;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider.Tvdb;

/// <summary>
/// Order of the artworks TheTVDB offers for one type: language, then size, then its own score. The
/// score has no scale to weigh against a size, unlike the ratings of TMDb.
/// </summary>
internal static class TvdbArtworkRanking
{
    private const string English = "eng";

    public static TvdbArtwork? PickBest(IEnumerable<TvdbArtwork>? artworks, int type, string? tvdbLanguage) =>
        artworks?
            .Where(artwork => artwork.Type == type && !string.IsNullOrWhiteSpace(artwork.Image))
            .OrderByQuality(tvdbLanguage)
            .FirstOrDefault();

    public static IOrderedEnumerable<TvdbArtwork> OrderByQuality(
        this IEnumerable<TvdbArtwork> artworks,
        string? tvdbLanguage) =>
        artworks
            .OrderByDescending(artwork => LanguageRank(artwork, tvdbLanguage))
            .ThenByDescending(SizeRank)
            .ThenByDescending(artwork => artwork.Score ?? 0)
            .ThenByDescending(artwork => (artwork.Width ?? 0) * (artwork.Height ?? 0));

    /// <summary>A language on a backdrop means a title is printed on it: none is best there.</summary>
    private static int LanguageRank(TvdbArtwork artwork, string? tvdbLanguage)
    {
        if (TvdbArtworkTypes.MapToPictureType(artwork.Type) is MetadataPictureType.Backdrop)
            return string.IsNullOrWhiteSpace(artwork.Language) ? 1 : 0;

        if (tvdbLanguage is not null
            && string.Equals(artwork.Language, tvdbLanguage, StringComparison.OrdinalIgnoreCase))
            return 2;

        return string.Equals(artwork.Language, English, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    private static int SizeRank(TvdbArtwork artwork) =>
        (TvdbArtworkTypes.MapToPictureType(artwork.Type), artwork.Width ?? 0) switch
        {
            (MetadataPictureType.Backdrop, >= 3840) => 2,
            (MetadataPictureType.Backdrop, >= 1920) => 1,
            (MetadataPictureType.Poster, >= 1000) => 1,
            (MetadataPictureType.Logo, >= 500) => 1,
            _ => 0
        };
}
