using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Metadatas;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Models;

/// <summary>A line of a playlist, standard or dynamic: a track, a movie or an episode.</summary>
public sealed record PlaylistRowViewModel
{
    public Guid Id { get; init; }
    public Guid MediaId { get; init; }
    public MediaType MediaType { get; init; }
    public required string Title { get; init; }
    public string? ArtistName { get; init; }
    public Guid? ArtistId { get; init; }
    public string? AlbumTitle { get; init; }
    public string? Genre { get; init; }
    public Guid? IndexedFileId { get; init; }

    /// <summary>For the player, the mosaic and the downloads.</summary>
    public string? CoverUrl { get; init; }
    public string? CoverDominantColor { get; init; }

    /// <summary>For the line: a wide picture when the item is a video.</summary>
    public string? RowImageUrl { get; init; }

    /// <summary>The video has no wide picture: its poster stands in the frame, whole.</summary>
    public bool RowImageIsPoster { get; init; }
    public double Duration { get; init; }
    public int? UserRating { get; init; }
    public int? ReleaseYear { get; init; }
    public Guid? SerieId { get; init; }
    public string? SerieTitle { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }
    public bool Watched { get; set; }
    public double Progress { get; set; }

    public bool IsMusic => MediaType is MediaType.MusicTrack;
    public bool IsUnavailable => IndexedFileId is null;

    /// <summary>The page of a video. A track plays instead.</summary>
    public string? Href => MediaType switch
    {
        MediaType.Movie => $"/movies/{MediaId}",
        MediaType.SerieEpisode when SerieId is { } serieId && SeasonNumber is { } season && EpisodeNumber is { } episode =>
            $"/series/{serieId}/seasons/{season}/episodes/{episode}",
        _ => null
    };

    public static PlaylistRowViewModel From(PlaylistItemDto item, MediaType mediaType, IK7ServerService apiClient, string untitled)
    {
        var cover = Picture(item, MetadataPictureType.Cover)
            ?? Picture(item, MetadataPictureType.Poster)
            ?? Picture(item, MetadataPictureType.Still);
        var isMusic = mediaType is MediaType.MusicTrack;
        var wide = isMusic ? null : Picture(item, MetadataPictureType.Still) ?? Picture(item, MetadataPictureType.Backdrop);
        var coverUrl = Url(cover, MetadataPictureSize.Small, apiClient);

        return new()
        {
            Id = item.Id,
            MediaId = item.MediaId,
            MediaType = mediaType,
            Title = item.MediaTitle ?? untitled,
            ArtistName = item.ArtistName,
            ArtistId = item.ArtistId,
            AlbumTitle = item.AlbumTitle,
            Genre = item.Genre,
            IndexedFileId = item.IndexedFileId,
            CoverUrl = coverUrl,
            CoverDominantColor = cover?.DominantColor,
            RowImageUrl = Url(wide, MetadataPictureSize.Small, apiClient) ?? coverUrl,
            RowImageIsPoster = !isMusic && wide is null,
            Duration = item.Duration ?? 0,
            UserRating = item.UserRating,
            ReleaseYear = item.ReleaseYear,
            SerieId = item.SerieId,
            SerieTitle = item.SerieTitle,
            SeasonNumber = item.SeasonNumber,
            EpisodeNumber = item.EpisodeNumber,
            Watched = item.UserState?.IsCompleted ?? false,
            Progress = item.UserState?.ProgressPercentage ?? 0
        };
    }

    public AudioQueueItem? ToQueueItem() =>
        IndexedFileId is not { } indexedFileId
            ? null
            : new AudioQueueItem
            {
                IndexedFileId = indexedFileId,
                MediaId = MediaId,
                Title = Title,
                Artist = ArtistName,
                ArtistId = ArtistId,
                AlbumTitle = AlbumTitle,
                Genre = Genre,
                CoverUrl = CoverUrl,
                CoverDominantColor = CoverDominantColor,
                Duration = Duration,
                UserRating = UserRating
            };

    private static MetadataPictureDto? Picture(PlaylistItemDto item, MetadataPictureType type) =>
        item.Pictures?.FirstOrDefault(p => p.Type == type);

    private static string? Url(MetadataPictureDto? picture, MetadataPictureSize size, IK7ServerService apiClient) =>
        apiClient.GetAbsoluteUri(picture?.GetUri(size)?.OriginalString)?.AbsoluteUri;
}
