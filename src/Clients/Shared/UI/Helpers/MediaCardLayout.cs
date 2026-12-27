using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Poster / cover / still geometry for browse grids and their skeletons.
/// </summary>
public static class MediaCardLayout
{
    public const int BrowsePosterWidth = 160;

    /// <summary>
    /// Least width of a wide card in a grid. The columns share what is left, which brings the
    /// cards around the 320px they have in a carousel (<c>--carousel-slide-width</c>).
    /// </summary>
    public const int BrowseBackdropWidth = 250;

    public static MediaCardVariant VariantForBrowseMediaType(MediaType mediaType) => mediaType switch
    {
        MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist => MediaCardVariant.Cover,
        MediaType.SerieEpisode => MediaCardVariant.Backdrop,
        _ => MediaCardVariant.Poster
    };

    public static float GridAspectRatio(MediaCardVariant variant) => variant switch
    {
        MediaCardVariant.Cover => 1f,
        MediaCardVariant.Backdrop => 9f / 16f,
        _ => 1.5f
    };

    /// <summary>Least width of a card in a grid, before the columns share what is left.</summary>
    public static int GridItemWidth(MediaCardVariant variant) =>
        variant is MediaCardVariant.Backdrop ? BrowseBackdropWidth : BrowsePosterWidth;

    /// <summary>CSS <c>aspect-ratio</c> list (width / height) for placeholders.</summary>
    public static string CssRatio(MediaCardVariant variant) => variant switch
    {
        MediaCardVariant.Cover => "1 / 1",
        MediaCardVariant.Backdrop => "16 / 9",
        _ => "2 / 3"
    };
}
