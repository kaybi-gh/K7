using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

public static class TableMediaThumbHelper
{
    public enum Size
    {
        Standard,
        Compact,
        Large
    }

    public static MediaType? ParseMediaType(string? value) =>
        Enum.TryParse<MediaType>(value, ignoreCase: true, out var type) ? type : null;

    public static (int MaxWidth, int MaxHeight) GetMaxSize(MediaType? mediaType, Size size)
    {
        var maxHeight = size switch
        {
            Size.Compact => 32,
            Size.Large => 48,
            _ => 40
        };

        return mediaType switch
        {
            MediaType.SerieEpisode => ((int)Math.Round(maxHeight * 16.0 / 9.0), maxHeight),
            MediaType.Movie or MediaType.Serie or MediaType.SerieSeason =>
                ((int)Math.Round(maxHeight * 2.0 / 3.0), maxHeight),
            MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist => (maxHeight, maxHeight),
            _ => (maxHeight, maxHeight)
        };
    }

    /// <param name="wide">The picture is a backdrop, whatever the type of the media.</param>
    public static string BuildStyle(MediaType? mediaType, Size size, bool wide = false)
    {
        var (width, height) = GetMaxSize(wide ? MediaType.SerieEpisode : mediaType, size);
        return FormattableString.Invariant(
            $"--table-media-thumb-width:{width}px;--table-media-thumb-height:{height}px;--table-media-thumb-max-width:{width}px;--table-media-thumb-max-height:{height}px");
    }
}
