using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas;
using K7.Shared.Dtos.Entities.Persons;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;

using K7.Shared.Enums;

namespace K7.Shared.Interfaces;

public interface IMediaService
{
    Task<List<MediaFormatDto>> GetMediaFormatsAsync(CancellationToken cancellationToken = default);
    Task<MovieDto?> GetMovieAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false);
    Task<MediaDto?> GetMediaAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false);
    Task<PaginatedListDto<LiteMediaDto>?> GetLiteMediasAsync(GetMediasWithPaginationQuery query, CancellationToken cancellationToken = default);
    Task<PaginatedListDto<LiteMediaDto>?> QueryMediasAsync(QueryMediasRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Lyrics of a music track. The server looks them up online once when the track has none.
    /// Null when the request failed.
    /// </summary>
    Task<TrackLyricsDto?> FetchTrackLyricsAsync(Guid mediaId, CancellationToken cancellationToken = default);
    Task<MediaTagsDto?> GetMediaTagsAsync(GetMediaTagsQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>?> GetMediaBrowseFilterSuggestionsAsync(GetMediaBrowseFilterSuggestionsQuery query, CancellationToken cancellationToken = default);
    Task<PaginatedListDto<HomeFeedItemDto>?> GetHomeFeedAsync(GetHomeFeedQuery query, CancellationToken cancellationToken = default);
    Task<PersonDto?> GetPersonAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false);
    Task<PaginatedListDto<PersonDto>?> GetPersonsAsync(GetPersonsWithPaginationQuery query, CancellationToken cancellationToken = default);
    /// <summary>
    /// Searches the metadata providers. With <paramref name="mediaId"/> set to a music album, the
    /// results are scored against the files of that album and the best match comes first.
    /// </summary>
    Task<IEnumerable<MetadataSearchResult>> SearchMetadataAsync(string query, int? year = null, string? providerId = null, MediaType? mediaType = null, Guid? libraryId = null, string? language = null, Guid? mediaId = null, CancellationToken cancellationToken = default);
    Task ReidentifyIndexedFileAsync(Guid id, ReidentifyIndexedFileRequest request, CancellationToken cancellationToken = default);
    Task ReidentifyMediaAsync(Guid id, ReidentifyMediaRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Where an episode reads its metadata from, with the episodes of one season of one provider
    /// to choose another from (the current ones when none is named).
    /// </summary>
    Task<EpisodeMetadataSourceDto?> GetEpisodeMetadataSourceAsync(Guid episodeId, string? providerName = null, int? seasonNumber = null, CancellationToken cancellationToken = default);

    /// <summary>Tells which episode of a provider an episode is; no provider goes back to its own number.</summary>
    Task SetEpisodeMetadataSourceAsync(Guid episodeId, SetEpisodeMetadataSourceRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Settles a music album on its local description (tags and folders) and closes its identification review.
    /// </summary>
    Task KeepLocalMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drops the decision an administrator settled on a music album and runs the automatic identification on its files again.
    /// </summary>
    Task RestartMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default);
    Task RefreshMediaMetadataAsync(Guid id, CancellationToken cancellationToken = default);
    Task UpdateMediaMetadataAsync(Guid id, UpdateMediaMetadataRequest request, CancellationToken cancellationToken = default);
    Task<Guid> UploadMediaPictureAsync(Guid mediaId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default);
    Task DeleteMediaPictureAsync(Guid mediaId, Guid pictureId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProviderImageDto>> GetMediaProviderImagesAsync(Guid mediaId, CancellationToken cancellationToken = default);
    Task<Guid> ImportMediaPictureFromUrlAsync(Guid mediaId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default);
    Task<Guid?> GenerateEpisodeStillFromSourceAsync(Guid mediaId, CancellationToken cancellationToken = default);
    Task RefreshPersonMetadataAsync(Guid id, CancellationToken cancellationToken = default);
    Task UpdatePersonMetadataAsync(Guid id, UpdatePersonMetadataRequest request, CancellationToken cancellationToken = default);
    Task<Guid> UploadPersonPictureAsync(Guid personId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default);
    Task DeletePersonPictureAsync(Guid personId, CancellationToken cancellationToken = default);
    Task<Guid> ImportPersonPictureFromUrlAsync(Guid personId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProviderImageDto>> GetPersonProviderImagesAsync(Guid personId, CancellationToken cancellationToken = default);
    Task<LiteSerieEpisodeDto?> GetNextEpisodeAsync(Guid serieId, Guid currentEpisodeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Episode the series page offers to play for the current user: in progress, otherwise the
    /// first unwatched one, otherwise the first episode. Null when nothing is playable.
    /// </summary>
    Task<LiteSerieEpisodeDto?> GetEpisodeToPlayAsync(Guid serieId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MediaSegmentDto>> GetMediaSegmentsAsync(Guid mediaId, CancellationToken cancellationToken = default);
    Task DetectMediaSegmentsAsync(Guid seasonId, CancellationToken cancellationToken = default);
    /// <summary>Absolute or relative URI for the media theme song stream, or null if none.</summary>
    string? GetMediaThemeSongUrl(Guid mediaId);
    Task<List<LiteMediaDto>> GetSimilarMediaAsync(Guid mediaId, CancellationToken cancellationToken = default);

    /// <summary>The rows of other titles of a movie or serie page. A row not asked for comes back empty.</summary>
    Task<MediaSuggestionsDto> GetMediaSuggestionsAsync(Guid mediaId, bool similar = true, bool samePerson = true, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LiteMusicTrackDto>> GetArtistTopTracksAsync(Guid artistId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LiteMusicArtistDto>> GetSimilarMusicArtistsAsync(Guid artistId, int count = 12, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PlayedMusicTrackDto>> GetTopMusicTracksAsync(Guid[]? libraryIds = null, int count = 20, CancellationToken cancellationToken = default);
    Task<MusicHitParadeDto?> GetMusicHitParadeAsync(
        string period = MusicHitParadePeriods.All,
        string scope = MusicHitParadeScopes.Personal,
        int count = 50,
        DateTime? from = null,
        DateTime? to = null,
        int? year = null,
        int? month = null,
        string? season = null,
        CancellationToken cancellationToken = default);
    Task<List<PersonKnownForItemDto>> GetPersonKnownForAsync(Guid personId, CancellationToken cancellationToken = default);
    Task<SetMediaWatchStateResultDto?> SetMediaWatchStateAsync(Guid mediaId, bool watched, WatchStateScope scope = WatchStateScope.Item, CancellationToken cancellationToken = default);
    Task DismissFromContinueWatchingAsync(Guid mediaId, CancellationToken cancellationToken = default);
}
