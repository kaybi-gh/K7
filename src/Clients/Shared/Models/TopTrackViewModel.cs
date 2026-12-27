using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Models;

/// <summary>A track of a ranking, with what the player needs to play it.</summary>
/// <param name="Track">The track.</param>
/// <param name="Plays">How many times it was played. Null when the ranking does not count that.</param>
public sealed record TopTrackViewModel(AudioQueueItem Track, int? Plays = null)
{
    /// <summary>Null for a track without a file: nothing to play.</summary>
    public static TopTrackViewModel? From(PlayedMusicTrackDto item, IK7ServerService apiClient, string untitled)
    {
        var track = item.Track;
        if (track.IndexedFileId is not { } indexedFileId)
            return null;

        var picture = track.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? track.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster);

        return new TopTrackViewModel(
            new AudioQueueItem
            {
                IndexedFileId = indexedFileId,
                MediaId = track.Id,
                Title = track.Title ?? untitled,
                Artist = track.ArtistName,
                ArtistId = track.ArtistId,
                AlbumId = track.AlbumId,
                AlbumTitle = track.AlbumTitle,
                Genre = track.Genre,
                CoverUrl = apiClient.GetAbsoluteUri(picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri,
                CoverDominantColor = picture?.DominantColor,
                Duration = track.Duration ?? 0,
                UserRating = track.UserRating
            },
            item.PlayCount);
    }
}
