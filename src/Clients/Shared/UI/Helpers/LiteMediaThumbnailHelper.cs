using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Clients.Shared.UI.Helpers;

public static class LiteMediaThumbnailHelper
{
    public static MetadataPictureDto? ResolvePicture(LiteMediaDto item) =>
        LiteMediaPictureResolver.ResolvePicture(item);

    /// <summary>The picture of a line: a wide one for the videos that have it.</summary>
    public static MetadataPictureDto? ResolveRowPicture(LiteMediaDto item) =>
        (item is LiteMovieDto or LiteSerieDto ? item.Pictures?.FirstOrDefault(p => p.Type is MetadataPictureType.Backdrop) : null)
        ?? ResolvePicture(item);

    public enum ThumbShape
    {
        Square,
        Widescreen,
        Poster
    }

    public static ThumbShape GetThumbShape(LiteMediaDto item) =>
        item switch
        {
            LiteSerieEpisodeDto or LiteMovieDto or LiteSerieDto => ThumbShape.Widescreen,
            LiteSerieSeasonDto => ThumbShape.Poster,
            _ => ThumbShape.Square
        };

    public static string GetShapeClass(ThumbShape shape) =>
        shape switch
        {
            ThumbShape.Widescreen => "library-list-item--widescreen",
            ThumbShape.Poster => "library-list-item--poster",
            _ => "library-list-item--square"
        };
}
