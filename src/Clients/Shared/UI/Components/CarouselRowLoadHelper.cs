using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Components;

internal static class CarouselRowLoadHelper
{
    public static bool ShouldReload(string? cachedKey, string newKey, int itemCount) =>
        cachedKey != newKey || itemCount == 0;

    /// <summary>The shape of the cards a row will show: covers when it only holds music.</summary>
    public static MediaCardVariant SkeletonVariant(IReadOnlyCollection<MediaType>? mediaTypes) =>
        mediaTypes is { Count: > 0 }
        && mediaTypes.All(type => type is MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist)
            ? MediaCardVariant.Cover
            : MediaCardVariant.Poster;
}
