using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas;
using K7.Shared.Dtos.Entities.Persons;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Dtos.Entities.Reviews;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Scrobbling;
using K7.Shared.Dtos.Search;
using K7.Shared.Dtos.SharedProfiles;
using K7.Shared.Dtos.Users;
using K7.Shared.Enums;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using K7.Shared.Json;
using K7.Shared.QueryBuilders;

namespace K7.Shared.Services;

public partial class K7ServerService : IK7ServerService, IMediaService, ILibraryService, IPlaylistService, ICollectionService, ISearchService, IStreamingService, IDeviceApiService, IUserAdminService, IRatingService, IReviewService, ISocialUserService, IServerInfoService, IBackgroundTaskService, IDiagnosticsService, IUserPreferencesService, IServerPreferencesService, IDownloadService, INotificationAdminService, IFederationService, IApiKeyAdminService, IClientAppPasswordUserService, IMusicIntelligenceAdminService, IMusicIntelligenceClientService, ISharedProfileApi, ITranscodeAdminService, IScrobblingAdminService, IScrobblingUserService, IMusicSessionApi, IMediaShareService, IRetrospectiveService, IDiscoveryService
{
    public HttpClient HttpClient { get; }
    private readonly JsonSerializerOptions _serializerOptions;

    public K7ServerService(HttpClient httpClient)
    {
        HttpClient = httpClient;

        _serializerOptions = K7JsonContext.Default.Options;
    }

    public Uri? GetAbsoluteUri(string? relativePath)
    {
        return HttpClient.BaseAddress is not null && !string.IsNullOrEmpty(relativePath)
            ? new Uri(HttpClient.BaseAddress, relativePath)
            : null;
    }

    public async Task<Guid> CreateDeviceAsync(CreateDeviceRequest request, CancellationToken cancellationToken = default)
    {
        var requestUri = CreateDeviceRequestUriBuilder.Route;
        var responseMessage = await HttpClient.PostAsK7JsonAsync(requestUri, request, _serializerOptions);
        responseMessage.EnsureSuccessStatusCode();
        var result = await responseMessage.Content.ReadFromK7JsonAsync<GetDeviceQuery>(_serializerOptions, cancellationToken);
        return result!.Id;
    }

    public async Task UpdateDeviceAsync(Guid deviceId, UpdateDeviceRequest request, CancellationToken cancellationToken = default)
    {
        var responseMessage = await HttpClient.PutAsK7JsonAsync($"api/devices/{deviceId}", request, _serializerOptions, cancellationToken);
        responseMessage.EnsureSuccessStatusCode();
    }

    public async Task AttachCurrentUserToDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        var responseMessage = await HttpClient.PostAsync($"/api/devices/{deviceId}/attach-user", null, cancellationToken);
        responseMessage.EnsureSuccessStatusCode();
    }

    public async Task<PaginatedListDto<DeviceDto>?> GetDevicesAsync(GetDevicesQuery? query = null, CancellationToken cancellationToken = default)
    {
        var requestUri = GetDevicesQueryUriBuilder.Build(query);
        using var response = await HttpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromK7JsonAsync<PaginatedListDto<DeviceDto>>(_serializerOptions, cancellationToken);
        return page is null ? null : page with { FilteredByServer = response.Headers.Contains(PagingHeaders.TotalCount) };
    }

    public async Task<DeviceDto?> GetDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        using var response = await HttpClient.GetAsync($"api/devices/{deviceId}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<DeviceDto>(_serializerOptions, cancellationToken);
    }

    public async Task<int> DeleteDevicesAsync(IReadOnlyList<Guid> deviceIds, CancellationToken cancellationToken = default)
    {
        var failed = 0;
        var oneByOne = false;
        foreach (var batch in deviceIds.Chunk(100))
        {
            if (!oneByOne)
            {
                try
                {
                    using var response = await HttpClient.PostAsK7JsonAsync(
                        "api/devices/bulk-delete",
                        new BulkDeleteDevicesRequest { Ids = batch },
                        _serializerOptions,
                        cancellationToken);
                    // A server that predates the route: its devices go one by one.
                    oneByOne = response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed;
                    if (!oneByOne)
                    {
                        if (!response.IsSuccessStatusCode)
                            failed += batch.Length;
                        continue;
                    }
                }
                catch (HttpRequestException)
                {
                    failed += batch.Length;
                    continue;
                }
            }

            foreach (var id in batch)
            {
                try
                {
                    await DeleteDeviceAsync(id, cancellationToken);
                }
                catch (HttpRequestException)
                {
                    failed++;
                }
            }
        }

        return failed;
    }

    public async Task DeleteDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/devices/{deviceId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<MediaFormatDto>> GetMediaFormatsAsync(CancellationToken cancellationToken = default)
    {
        // A 401 before the Bearer is on the client must fail the probe. Swallowing it
        // as an empty catalog made every local codec look unsupported.
        var formats = await HttpClient.GetFromK7JsonAsync<List<MediaFormatDto>>("api/media-formats", _serializerOptions, cancellationToken);
        return formats ?? [];
    }

    public async Task<MovieDto?> GetMovieAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false)
    {
        try
        {
            var url = BuildMediaUrl(id, bypassCache);
            return await HttpClient.GetFromK7JsonAsync<MovieDto>(url, _serializerOptions, cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return null;
        }
    }

    public async Task<PaginatedListDto<LiteMediaDto>?> GetLiteMediasAsync(GetMediasWithPaginationQuery query, CancellationToken cancellationToken = default)
    {
        var requestUri = GetMediasWithPaginationQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<LiteMediaDto>>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<LiteMediaDto>?> QueryMediasAsync(QueryMediasRequest request, CancellationToken cancellationToken = default)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Query, "api/medias")
        {
            Content = request.ToK7JsonContent(_serializerOptions)
        };

        using var response = await HttpClient.SendAsync(httpRequest, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<PaginatedListDto<LiteMediaDto>>(_serializerOptions, cancellationToken);
    }

    public async Task<MediaTagsDto?> GetMediaTagsAsync(GetMediaTagsQuery query, CancellationToken cancellationToken = default)
    {
        var requestUri = GetMediaTagsQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<MediaTagsDto>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<string>?> GetMediaBrowseFilterSuggestionsAsync(
        GetMediaBrowseFilterSuggestionsQuery query,
        CancellationToken cancellationToken = default)
    {
        var requestUri = GetMediaBrowseFilterSuggestionsQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<IReadOnlyList<string>>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<HomeFeedItemDto>?> GetHomeFeedAsync(GetHomeFeedQuery query, CancellationToken cancellationToken = default)
    {
        var requestUri = GetHomeFeedQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<HomeFeedItemDto>>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<MediaDto?> GetMediaAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false)
    {
        try
        {
            var url = BuildMediaUrl(id, bypassCache);
            return await HttpClient.GetFromK7JsonAsync<MediaDto>(url, _serializerOptions, cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return null;
        }
    }

    private static string BuildMediaUrl(Guid id, bool bypassCache) =>
        bypassCache
            ? $"api/medias/{id}?nocache={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"
            : $"api/medias/{id}";

    public async Task<PersonDto?> GetPersonAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false)
    {
        var url = bypassCache
            ? $"api/persons/{id}?nocache={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"
            : $"api/persons/{id}";
        return await HttpClient.GetFromK7JsonAsync<PersonDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<PersonDto>?> GetPersonsAsync(GetPersonsWithPaginationQuery query, CancellationToken cancellationToken = default)
    {
        var requestUri = GetPersonsWithPaginationQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<PersonDto>>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<IndexedFileStreamUri?> GetIndexedFileStreamUriAsync(GetIndexedFileStreamsUriQuery query, CancellationToken cancellationToken = default)
    {
        var requestUri = GetIndexedFileStreamsUriQueryUriBuilder.Build(query);
        return await HttpClient.GetFromK7JsonAsync<IndexedFileStreamUri>(requestUri, _serializerOptions, cancellationToken);
    }

    public async Task<StreamingSessionDto?> CreateStreamSessionAsync(CreateStreamSessionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/stream-sessions", request, _serializerOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            // Propagate the status code so callers can map 422 (media indexed but not probed yet)
            // to a friendly "media preparing" message instead of a raw error.
            throw new HttpRequestException($"Creating stream session failed with status {response.StatusCode}: {content}", inner: null, statusCode: response.StatusCode);
        }

        return await response.Content.ReadFromK7JsonAsync<StreamingSessionDto>(_serializerOptions, cancellationToken);
    }

    public async Task<StreamingSessionDto?> CreateRemoteStreamSessionAsync(CreateRemoteStreamSessionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/remote-stream-sessions", request, _serializerOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Creating remote stream session failed with status {response.StatusCode}: {content}", inner: null, statusCode: response.StatusCode);
        }

        return await response.Content.ReadFromK7JsonAsync<StreamingSessionDto>(_serializerOptions, cancellationToken);
    }

    public async Task ReportPlaybackProgressAsync(Guid mediaId, Guid sessionId, Guid referenceId, double position, double duration, int state, Guid? deviceId = null, Guid? playlistId = null, Guid? sharedProfileId = null, Guid? syncPlayGroupId = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, Guid? indexedFileId = null, CancellationToken cancellationToken = default)
    {
        var payload = new PlaybackProgressBody(mediaId, sessionId, referenceId, position, duration, state, deviceId, playlistId, sharedProfileId, syncPlayGroupId, audioTrackIndex, subtitleTrackIndex, indexedFileId);
        var response = await HttpClient.PostAsK7JsonAsync("api/medias/playback-progress", payload, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<string?> GenerateEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/stream-sessions/{streamSessionId}/ephemeral-token", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromK7JsonAsync<EphemeralTokenResponse>(_serializerOptions, cancellationToken);
        return result?.Token;
    }

    public async Task RevokeEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/stream-sessions/{streamSessionId}/ephemeral-token", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<SubtitleVttAvailability> GetSubtitleVttAvailabilityAsync(Guid indexedFileId, int subtitleTrackIndex, CancellationToken cancellationToken = default)
    {
        // Status the VTT endpoint answers while ffmpeg extracts the track.
        const int SubtitleVttExtractionStatusCode = 503;

        try
        {
            var requestUri = GetIndexedFileSubtitleVttQueryUriBuilder.Build(indexedFileId, subtitleTrackIndex).TrimStart('/');
            using var response = await HttpClient.GetAsync(requestUri, cancellationToken);
            if ((int)response.StatusCode == SubtitleVttExtractionStatusCode)
                return SubtitleVttAvailability.Extracting;
            if (!response.IsSuccessStatusCode)
                return SubtitleVttAvailability.Unavailable;

            var vtt = await response.Content.ReadAsStringAsync(cancellationToken);
            return SubtitleVttFormat.IsPartial(vtt) ? SubtitleVttAvailability.Extracting : SubtitleVttAvailability.Ready;
        }
        catch (HttpRequestException)
        {
            return SubtitleVttAvailability.Unavailable;
        }
    }

    public async Task<TrackLyricsDto?> FetchTrackLyricsAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await HttpClient.PostAsync($"api/medias/{mediaId}/lyrics", null, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadFromK7JsonAsync<TrackLyricsDto>(_serializerOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public async Task RateMediaAsync(Guid mediaId, int value, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/medias/{mediaId}/rating", new RatingValueBody(value), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<SetMediaWatchStateResultDto?> SetMediaWatchStateAsync(Guid mediaId, bool watched, WatchStateScope scope = WatchStateScope.Item, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/medias/{mediaId}/watch-state",
            new WatchStateBody(watched, scope),
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<SetMediaWatchStateResultDto>(_serializerOptions, cancellationToken);
    }

    public async Task DismissFromContinueWatchingAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{mediaId}/dismiss-continue-watching", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<WatchStatsDto?> GetWatchStatsAsync(string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (mediaType is not null) queryParams.Add($"mediaType={Uri.EscapeDataString(mediaType)}");
        if (from is not null) queryParams.Add($"from={from.Value:O}");
        if (to is not null) queryParams.Add($"to={to.Value:O}");
        if (timeZoneId is not null) queryParams.Add($"timeZoneId={Uri.EscapeDataString(timeZoneId)}");
        var url = $"api/stats?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<WatchStatsDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task<PlaybackHistoryPageDto?> GetPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"page={page}", $"pageSize={pageSize}", $"period={Uri.EscapeDataString(period)}" };
        if (mediaType is not null) queryParams.Add($"mediaType={Uri.EscapeDataString(mediaType)}");
        if (from is not null) queryParams.Add($"from={from.Value:O}");
        if (to is not null) queryParams.Add($"to={to.Value:O}");
        if (!string.IsNullOrWhiteSpace(q)) queryParams.Add($"q={Uri.EscapeDataString(q)}");
        var url = $"api/stats/history?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<PlaybackHistoryPageDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task ReassignPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/stats/history/{referenceId}/assignment",
            new ReassignPlaybackHistoryRequest { SharedProfileId = sharedProfileId },
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeletePlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/stats/history/{referenceId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ReassignAdminPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/admin/stats/history/{referenceId}/assignment",
            new ReassignPlaybackHistoryRequest { SharedProfileId = sharedProfileId },
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAdminPlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/admin/stats/history/{referenceId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<SharedProfileDto>> GetAdminSharedProfilesAsync(CancellationToken cancellationToken = default)
    {
        var groups = await HttpClient.GetFromK7JsonAsync<List<SharedProfileDto>>(
            "api/admin/shared-profiles",
            _serializerOptions,
            cancellationToken);
        return groups ?? [];
    }

    public async Task<List<LiteMediaDto>?> GetMusicRadioAsync(string radioType, Guid[]? libraryIds = null, Guid[]? libraryGroupIds = null, Guid? seedTrackId = null, Guid? seedArtistId = null, string? genre = null, int limit = 50, Guid[]? excludeIds = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"radioType={Uri.EscapeDataString(radioType)}" };
        if (libraryIds is { Length: > 0 })
        {
            foreach (var libraryId in libraryIds)
                queryParams.Add($"libraryIds={libraryId}");
        }
        if (libraryGroupIds is { Length: > 0 })
        {
            foreach (var libraryGroupId in libraryGroupIds)
                queryParams.Add($"libraryGroupIds={libraryGroupId}");
        }
        if (seedTrackId.HasValue) queryParams.Add($"seedTrackId={seedTrackId.Value}");
        if (seedArtistId.HasValue) queryParams.Add($"seedArtistId={seedArtistId.Value}");
        if (!string.IsNullOrWhiteSpace(genre)) queryParams.Add($"genre={Uri.EscapeDataString(genre)}");
        if (limit != 50) queryParams.Add($"limit={limit}");
        if (excludeIds is { Length: > 0 })
        {
            foreach (var excludeId in excludeIds)
                queryParams.Add($"excludeIds={excludeId}");
        }
        var url = $"api/music/radio?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<List<LiteMediaDto>>(url, _serializerOptions, cancellationToken);
    }

    public async Task<IEnumerable<MetadataSearchResult>> SearchMetadataAsync(string query, int? year = null, string? providerId = null, K7.Server.Domain.Enums.MediaType? mediaType = null, Guid? libraryId = null, string? language = null, Guid? mediaId = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string>();

        if (!string.IsNullOrWhiteSpace(query))
        {
            queryParams.Add($"query={Uri.EscapeDataString(query)}");
        }

        if (year.HasValue)
        {
            queryParams.Add($"year={year.Value}");
        }

        if (!string.IsNullOrWhiteSpace(providerId))
        {
            queryParams.Add($"providerId={Uri.EscapeDataString(providerId)}");
        }

        if (mediaType.HasValue)
        {
            queryParams.Add($"mediaType={(int)mediaType.Value}");
        }

        if (libraryId.HasValue)
        {
            queryParams.Add($"libraryId={libraryId.Value}");
        }

        if (!string.IsNullOrWhiteSpace(language))
        {
            queryParams.Add($"language={Uri.EscapeDataString(language)}");
        }

        if (mediaId.HasValue)
        {
            queryParams.Add($"mediaId={mediaId.Value}");
        }

        var queryString = string.Join("&", queryParams);
        var formats = await HttpClient.GetFromK7JsonAsync<IEnumerable<MetadataSearchResult>>($"api/metadata/search?{queryString}", _serializerOptions, cancellationToken);
        return formats ?? [];
    }

    public async Task ReidentifyIndexedFileAsync(Guid id, ReidentifyIndexedFileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/indexed-files/{id}/reidentify", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ReidentifyMediaAsync(Guid id, ReidentifyMediaRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/medias/{id}/reidentify", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<EpisodeMetadataSourceDto?> GetEpisodeMetadataSourceAsync(Guid episodeId, string? providerName = null, int? seasonNumber = null, CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(providerName))
            query.Add($"provider={Uri.EscapeDataString(providerName)}");
        if (seasonNumber is { } season)
            query.Add($"season={season}");

        var url = query.Count == 0
            ? $"api/medias/{episodeId}/metadata-source"
            : $"api/medias/{episodeId}/metadata-source?{string.Join("&", query)}";
        return await HttpClient.GetFromK7JsonAsync<EpisodeMetadataSourceDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task SetEpisodeMetadataSourceAsync(Guid episodeId, SetEpisodeMetadataSourceRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/medias/{episodeId}/metadata-source", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task KeepLocalMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{id}/identification/keep-local", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RestartMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{id}/identification/restart", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RefreshMediaMetadataAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{id}/refresh-metadata", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateMediaMetadataAsync(Guid id, UpdateMediaMetadataRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/medias/{id}/metadata", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<Guid> UploadMediaPictureAsync(Guid mediaId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync($"api/medias/{mediaId}/pictures?pictureType={pictureType}", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task DeleteMediaPictureAsync(Guid mediaId, Guid pictureId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/medias/{mediaId}/pictures/{pictureId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<ProviderImageDto>> GetMediaProviderImagesAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/medias/{mediaId}/provider-images", cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<IReadOnlyList<ProviderImageDto>>(_serializerOptions, cancellationToken) ?? [];
    }

    public async Task<Guid> ImportMediaPictureFromUrlAsync(Guid mediaId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/medias/{mediaId}/pictures/import", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<Guid?> GenerateEpisodeStillFromSourceAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{mediaId}/pictures/generate-from-source", null, cancellationToken);
        response.EnsureSuccessStatusCode();

        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;

        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RefreshPersonMetadataAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/persons/{id}/refresh-metadata", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdatePersonMetadataAsync(Guid id, UpdatePersonMetadataRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/persons/{id}/metadata", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadPersonPictureAsync(Guid personId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync($"api/persons/{personId}/pictures?pictureType={pictureType}", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task DeletePersonPictureAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/persons/{personId}/pictures", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> ImportPersonPictureFromUrlAsync(Guid personId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/persons/{personId}/pictures/import", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<ProviderImageDto>> GetPersonProviderImagesAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/persons/{personId}/provider-images", cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<IReadOnlyList<ProviderImageDto>>(_serializerOptions, cancellationToken) ?? [];
    }

    public async Task<LiteSerieEpisodeDto?> GetNextEpisodeAsync(Guid serieId, Guid currentEpisodeId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/medias/{serieId}/next-episode?currentEpisodeId={currentEpisodeId}", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<LiteSerieEpisodeDto>(_serializerOptions, cancellationToken);
    }

    public async Task<LiteSerieEpisodeDto?> GetEpisodeToPlayAsync(Guid serieId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/medias/{serieId}/next-episode", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<LiteSerieEpisodeDto>(_serializerOptions, cancellationToken);
    }

    public async Task<List<LibraryDto>> GetLibrariesAsync(CancellationToken cancellationToken = default)
    {
        var libraries = await HttpClient.GetFromK7JsonAsync<List<LibraryDto>>("api/libraries", _serializerOptions, cancellationToken);
        return libraries ?? [];
    }

    public async Task<List<LibraryGroupDto>> GetLibraryGroupsAsync(CancellationToken cancellationToken = default)
    {
        var groups = await HttpClient.GetFromK7JsonAsync<List<LibraryGroupDto>>("api/library-groups", _serializerOptions, cancellationToken);
        return groups ?? [];
    }

    public async Task<List<LibraryStatisticsDto>> GetLibraryStatisticsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<LibraryStatisticsDto>>("api/libraries/statistics", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<Guid> CreateLibraryAsync(CreateLibraryRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/libraries", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task IndexLibraryFilesAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/libraries/{libraryId}/index-files", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<int> QueueSubtitlePreExtractionAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/libraries/{libraryId}/subtitle-pre-extraction", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task<int> QueueLyricsFetchAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/libraries/{libraryId}/lyrics-fetch", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task RematchLibraryMediaAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/libraries/{libraryId}/rematch-media", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<int> RefreshLibraryMetadataAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/libraries/{libraryId}/refresh-metadata", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateLibraryAsync(Guid id, UpdateLibraryRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/libraries/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateLibraryGroupAsync(Guid id, UpdateLibraryGroupRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/library-groups/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteLibraryGroupAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/library-groups/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadLibraryGroupCoverAsync(Guid libraryGroupId, Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync($"api/library-groups/{libraryGroupId}/cover", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<Guid> SetLibraryGroupCoverFromPictureAsync(Guid libraryGroupId, Guid sourcePictureId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/library-groups/{libraryGroupId}/cover?sourcePictureId={sourcePictureId}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RemoveLibraryGroupCoverAsync(Guid libraryGroupId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/library-groups/{libraryGroupId}/cover", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<SharedProfileDto>> GetSharedProfilesAsync(CancellationToken cancellationToken = default)
    {
        var groups = await HttpClient.GetFromK7JsonAsync<List<SharedProfileDto>>("api/shared-profiles", _serializerOptions, cancellationToken);
        return groups ?? [];
    }

    public async Task<IReadOnlyList<DeviceLinkSharedProfileDto>> GetDeviceLinkSharedProfilesAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        var url = userId is null
            ? "api/shared-profiles/device-link"
            : $"api/shared-profiles/device-link?userId={userId:D}";
        var groups = await HttpClient.GetFromK7JsonAsync<List<DeviceLinkSharedProfileDto>>(url, _serializerOptions, cancellationToken);
        return groups ?? [];
    }

    public async Task<IReadOnlyList<SharedProfileMemberCandidateDto>> GetSharedProfileMemberCandidatesAsync(CancellationToken cancellationToken = default)
    {
        var candidates = await HttpClient.GetFromK7JsonAsync<List<SharedProfileMemberCandidateDto>>("api/shared-profiles/member-candidates", _serializerOptions, cancellationToken);
        return candidates ?? [];
    }

    public async Task<Guid> CreateSharedProfileAsync(CreateSharedProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/shared-profiles", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateSharedProfileAsync(Guid id, UpdateSharedProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/shared-profiles/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteSharedProfileAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/shared-profiles/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task SetSharedProfilePinAsync(Guid id, SetSharedProfilePinRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/shared-profiles/{id}/pin", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> VerifySharedProfilePinAsync(Guid id, string pin, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/shared-profiles/{id}/verify-pin", new PinBody(pin), _serializerOptions, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool?> SharedProfileExistsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await HttpClient.GetAsync($"api/shared-profiles/{id}/exists", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return true;

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return false;

            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    public async Task LeaveSharedProfileAsync(Guid id, LeaveSharedProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/shared-profiles/{id}/leave", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VideoPlaybackPolicySettingsDto> GetSharedProfileVideoPlaybackPolicyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<VideoPlaybackPolicySettingsDto>(
            $"api/shared-profiles/{id}/video-playback-policy", _serializerOptions, cancellationToken);
        return result ?? new VideoPlaybackPolicySettingsDto();
    }

    public async Task UpdateSharedProfileVideoPlaybackPolicyAsync(Guid id, VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/shared-profiles/{id}/video-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<AudioPlaybackPolicySettingsDto> GetSharedProfileAudioPlaybackPolicyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<AudioPlaybackPolicySettingsDto>(
            $"api/shared-profiles/{id}/audio-playback-policy", _serializerOptions, cancellationToken);
        return result ?? new AudioPlaybackPolicySettingsDto();
    }

    public async Task UpdateSharedProfileAudioPlaybackPolicyAsync(Guid id, AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/shared-profiles/{id}/audio-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task AssignSharedProfileContentRestrictionAsync(Guid id, Guid? contentRestrictionProfileId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/shared-profiles/{id}/content-restriction",
            new ContentRestrictionProfileBody(contentRestrictionProfileId),
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateSharedProfileAgeRestrictionAsync(Guid id, UpdateAgeRestrictionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/shared-profiles/{id}/age-restriction",
            request,
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<Guid>> GetSharedProfilePlaylistIdsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<Guid>>(
            $"api/shared-profiles/{id}/playlists", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task SharePlaylistToSharedProfileAsync(Guid id, Guid playlistId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/shared-profiles/{id}/playlists/{playlistId}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UnsharePlaylistFromSharedProfileAsync(Guid id, Guid playlistId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/shared-profiles/{id}/playlists/{playlistId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<HomeLayoutDto?> GetSharedProfileHomeLayoutAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/shared-profiles/{id}/home-layout", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<HomeLayoutDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateSharedProfileHomeLayoutAsync(Guid id, HomeLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/shared-profiles/{id}/home-layout", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteSharedProfileHomeLayoutAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/shared-profiles/{id}/home-layout", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UploadSharedProfileAvatarAsync(Guid id, Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        var streamContent = new StreamContent(stream);
        streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(GetImageContentType(fileName));
        content.Add(streamContent, "file", fileName);
        var response = await HttpClient.PostAsync($"api/shared-profiles/{id}/avatar", content, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task RemoveSharedProfileAvatarAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/shared-profiles/{id}/avatar", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<LibraryPictureDto>> GetLibraryPicturesAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<LibraryPictureDto>>($"api/libraries/{libraryId}/pictures", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task DeleteLibraryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/libraries/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<MetadataProviderInfoDto>> GetMetadataProvidersAsync(LibraryMediaType? mediaType = null, CancellationToken cancellationToken = default)
    {
        var uri = mediaType.HasValue
            ? $"api/metadata-providers?mediaType={mediaType.Value}"
            : "api/metadata-providers";
        var providers = await HttpClient.GetFromK7JsonAsync<List<MetadataProviderInfoDto>>(uri, _serializerOptions, cancellationToken);
        return providers ?? [];
    }

    public async Task<DirectoryContentDto?> GetDirectoriesAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        var requestUri = string.IsNullOrWhiteSpace(path)
            ? "api/filesystem/directories"
            : $"api/filesystem/directories?path={Uri.EscapeDataString(path)}";

        using var response = await HttpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<DirectoryContentDto>(_serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<LitePlaylistDto>?> GetPlaylistsAsync(int pageNumber = 1, int pageSize = 20, MediaType? mediaType = null, LibraryItemOrderingOption? orderBy = null, CancellationToken cancellationToken = default)
    {
        var url = $"api/playlists?pageNumber={pageNumber}&pageSize={pageSize}";
        if (mediaType.HasValue)
            url += $"&mediaType={(int)mediaType.Value}";
        if (orderBy.HasValue)
            url += $"&orderBy={orderBy.Value}";
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<LitePlaylistDto>>(url, _serializerOptions, cancellationToken);
    }

    public async Task<PlaylistDto?> GetPlaylistAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<PlaylistDto>($"api/playlists/{id}", _serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<PlaylistItemDto>?> GetPlaylistItemsAsync(Guid playlistId, int pageNumber = 1, int pageSize = 50, bool includeUnavailable = false, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<PlaylistItemDto>>(
            $"api/playlists/{playlistId}/items?pageNumber={pageNumber}&pageSize={pageSize}&includeUnavailable={includeUnavailable}", _serializerOptions, cancellationToken);
    }

    public async Task<Guid> CreatePlaylistAsync(CreatePlaylistRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/playlists", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdatePlaylistAsync(Guid id, UpdatePlaylistRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/playlists/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeletePlaylistAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/playlists/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadPlaylistCoverAsync(Guid playlistId, Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync($"api/playlists/{playlistId}/cover", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<Guid> SetPlaylistCoverFromPictureAsync(Guid playlistId, Guid sourcePictureId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/playlists/{playlistId}/cover?sourcePictureId={sourcePictureId}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RemovePlaylistCoverAsync(Guid playlistId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/playlists/{playlistId}/cover", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> AddPlaylistItemAsync(Guid playlistId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/playlists/{playlistId}/items", new MediaIdBody(mediaId), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RemovePlaylistItemAsync(Guid playlistId, Guid itemId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/playlists/{playlistId}/items/{itemId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task SetPlaylistOrderAsync(Guid playlistId, IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/playlists/{playlistId}/items/order",
            new SetPlaylistOrderRequest { ItemIds = itemIds },
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RecordPlaylistPlaybackAsync(Guid playlistId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/playlists/{playlistId}/record-playback", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<PaginatedListDto<LiteDynamicPlaylistDto>?> GetDynamicPlaylistsAsync(int pageNumber = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<LiteDynamicPlaylistDto>>(
            $"api/dynamic-playlists?pageNumber={pageNumber}&pageSize={pageSize}", _serializerOptions, cancellationToken);
    }

    public async Task<DynamicPlaylistDto?> GetDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<DynamicPlaylistDto>($"api/dynamic-playlists/{id}", _serializerOptions, cancellationToken);
    }

    public async Task<Guid> CreateDynamicPlaylistAsync(CreateDynamicPlaylistRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/dynamic-playlists", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateDynamicPlaylistAsync(Guid id, UpdateDynamicPlaylistRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/dynamic-playlists/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/dynamic-playlists/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task EvaluateDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/dynamic-playlists/{id}/evaluate", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<PaginatedListDto<LiteCollectionDto>?> GetCollectionsAsync(int pageNumber = 1, int pageSize = 20, MediaType? mediaType = null, bool? isPublic = null, LibraryItemOrderingOption? orderBy = null, CollectionKind? kind = null, bool includeHidden = false, CancellationToken cancellationToken = default)
    {
        var url = $"api/collections?pageNumber={pageNumber}&pageSize={pageSize}";
        if (mediaType.HasValue)
            url += $"&mediaType={(int)mediaType.Value}";
        if (isPublic.HasValue)
            url += $"&isPublic={isPublic.Value}";
        if (orderBy.HasValue)
            url += $"&orderBy={orderBy.Value}";
        if (kind.HasValue)
            url += $"&kind={kind.Value}";
        if (includeHidden)
            url += "&includeHidden=true";
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<LiteCollectionDto>>(url, _serializerOptions, cancellationToken);
    }

    public async Task<CollectionDto?> GetCollectionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<CollectionDto>($"api/collections/{id}", _serializerOptions, cancellationToken);
    }

    public async Task<PaginatedListDto<CollectionItemDto>?> GetCollectionItemsAsync(Guid collectionId, int pageNumber = 1, int pageSize = 50, bool includeUnavailable = false, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<CollectionItemDto>>(
            $"api/collections/{collectionId}/items?pageNumber={pageNumber}&pageSize={pageSize}&includeUnavailable={includeUnavailable}", _serializerOptions, cancellationToken);
    }

    public async Task<Guid> CreateCollectionAsync(CreateCollectionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/collections", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateCollectionAsync(Guid id, UpdateCollectionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/collections/{id}", request with { Id = id }, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteCollectionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/collections/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadCollectionCoverAsync(Guid collectionId, Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync($"api/collections/{collectionId}/cover", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<Guid> SetCollectionCoverFromPictureAsync(Guid collectionId, Guid sourcePictureId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/collections/{collectionId}/cover?sourcePictureId={sourcePictureId}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RemoveCollectionCoverAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/collections/{collectionId}/cover", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> AddCollectionItemAsync(Guid collectionId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/collections/{collectionId}/items", new MediaIdBody(mediaId), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task RemoveCollectionItemAsync(Guid collectionId, Guid itemId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/collections/{collectionId}/items/{itemId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task EvaluateCollectionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/collections/{id}/evaluate", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<GlobalSearchResultDto?> GlobalSearchAsync(string q, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<GlobalSearchResultDto>($"api/search?q={Uri.EscapeDataString(q)}&pageSize={pageSize}", _serializerOptions, cancellationToken);
    }

    public async Task<AboutInfoDto?> GetAboutInfoAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await HttpClient.GetFromK7JsonAsync<AboutInfoDto>("api/about", _serializerOptions, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task<ServerInfoDto?> GetServerInfoAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await HttpClient.GetFromK7JsonAsync<ServerInfoDto>("api/server-info", _serializerOptions, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task UpdateDefaultLanguageAsync(string language, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/settings/default-language", new LanguageBody(language), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateDefaultThemeAsync(string theme, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/settings/default-theme", new ThemeBody(theme), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateServerThemesAsync(IReadOnlyList<Theming.CustomThemeDto> themes, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/settings/themes", new ThemesBody(themes), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateDefaultCardStyleAsync(Theming.MediaCardPreferencesDto cards, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/settings/cards", new CardsBody(cards), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateDefaultSkinsAsync(Theming.ServerSkinsDto skins, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            "api/admin/settings/skins",
            new SkinsBody(skins.Default, skins.DeviceOverrides),
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<ActiveStreamDto>?> GetActiveStreamsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<ActiveStreamDto>>("api/admin/streams", _serializerOptions, cancellationToken);
    }

    public async Task<ServerMetricsHistoryDto?> GetServerMetricsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<ServerMetricsHistoryDto>("api/admin/metrics", _serializerOptions, cancellationToken);
    }

    public async Task<DiskUsageDto?> GetDiskUsageAsync(CancellationToken cancellationToken = default)
    {
        using var response = await HttpClient.GetAsync("api/admin/disk-usage", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<DiskUsageDto>(_serializerOptions, cancellationToken);
    }

    public async Task RefreshDiskUsageAsync(CancellationToken cancellationToken = default)
    {
        using var response = await HttpClient.PostAsync("api/admin/disk-usage/refresh", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<PlaybackHistoryPageDto?> GetAdminPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, Guid? userId = null, string period = "all", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"page={page}", $"pageSize={pageSize}", $"period={Uri.EscapeDataString(period)}" };
        if (mediaType is not null) queryParams.Add($"mediaType={Uri.EscapeDataString(mediaType)}");
        if (userId.HasValue) queryParams.Add($"userId={userId.Value}");
        if (from.HasValue) queryParams.Add($"from={from.Value:O}");
        if (to.HasValue) queryParams.Add($"to={to.Value:O}");
        if (!string.IsNullOrWhiteSpace(q)) queryParams.Add($"q={Uri.EscapeDataString(q)}");
        var url = $"api/admin/stats/history?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<PlaybackHistoryPageDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task<WatchStatsDto?> GetAdminWatchStatsAsync(string? mediaType = null, string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (mediaType is not null) queryParams.Add($"mediaType={Uri.EscapeDataString(mediaType)}");
        if (userId.HasValue) queryParams.Add($"userId={userId.Value}");
        if (from.HasValue) queryParams.Add($"from={from.Value:O}");
        if (to.HasValue) queryParams.Add($"to={to.Value:O}");
        if (timeZoneId is not null) queryParams.Add($"timeZoneId={Uri.EscapeDataString(timeZoneId)}");
        var url = $"api/admin/stats?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<WatchStatsDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task<AuthenticationInfoDto?> GetAuthenticationInfoAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<AuthenticationInfoDto>("api/admin/authentication-info", _serializerOptions, cancellationToken);
    }

    public async Task<PasswordPolicyDto> GetPasswordPolicyAsync(CancellationToken cancellationToken = default)
    {
        var info = await GetServerInfoAsync(cancellationToken);
        return info?.PasswordPolicy ?? PasswordPolicyDto.Defaults;
    }

    public async Task UpdatePasswordPolicyAsync(PasswordPolicyDto policy, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/password-policy", policy, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public Task<List<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default) =>
        GetUsersAsync(includeSystemUsers: false, cancellationToken);

    public async Task<List<UserDto>> GetUsersAsync(bool includeSystemUsers, CancellationToken cancellationToken = default)
    {
        var url = includeSystemUsers ? "api/users?includeSystem=true" : "api/users";
        var users = await HttpClient.GetFromK7JsonAsync<List<UserDto>>(url, _serializerOptions, cancellationToken);
        return users ?? [];
    }

    public Task<PaginatedListDto<UserDto>> GetUsersPageAsync(
        UsersPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        var filters = new Dictionary<string, string?>
        {
            ["role"] = request.Role,
            ["isActive"] = request.IsActive is { } active ? (active ? "true" : "false") : null,
            ["inactiveDays"] = request.InactiveDays?.ToString(CultureInfo.InvariantCulture),
            ["search"] = request.Search,
            ["sort"] = request.Sort.ToString()
        };
        var ids = (request.Ids ?? []).Select(id => KeyValuePair.Create("ids", (string?)id.ToString()));
        return GetArrayPageAsync<UserDto>("api/users", pageNumber, pageSize, filters.Concat(ids), cancellationToken);
    }

    public async Task<UserDto?> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await HttpClient.GetFromK7JsonAsync<UserDto>("api/users/me", _serializerOptions, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task UpdateUserRoleAsync(Guid userId, UpdateUserRoleRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/role", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserCapabilitiesAsync(Guid userId, UpdateUserCapabilitiesRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/capabilities", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/users/{userId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<UserDto> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/users", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return (await response.Content.ReadFromK7JsonAsync<UserDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task MergeUsersAsync(Guid sourceUserId, Guid targetUserId, MergeStrategy? strategy = null, CancellationToken cancellationToken = default)
    {
        var body = strategy is not null ? new MergeUsersRequest { Strategy = strategy } : null;
        var response = await HttpClient.PostAsK7JsonAsync($"api/users/{sourceUserId}/merge-into/{targetUserId}", body, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserPasswordAsync(Guid userId, ResetUserPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/users/{userId}/reset-password", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UnlockUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/users/{userId}/unlock", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RevokeUserSessionsAsync(Guid userId, Guid? keepDeviceId = null, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            $"api/users/{userId}/sessions/revoke",
            new RevokeUserSessionsRequest { KeepDeviceId = keepDeviceId },
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserGuardiansAsync(Guid userId, UpdateUserGuardiansRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/guardians", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<List<ManagedAccountDto>> GetManagedAccountsAsync(CancellationToken cancellationToken = default)
    {
        var accounts = await HttpClient.GetFromK7JsonAsync<List<ManagedAccountDto>>("api/users/me/managed-accounts", _serializerOptions, cancellationToken);
        return accounts ?? [];
    }

    public async Task UpdateProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/profile", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task UploadAvatarAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        var streamContent = new StreamContent(stream);
        streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(GetImageContentType(fileName));
        content.Add(streamContent, "file", fileName);
        var response = await HttpClient.PostAsync("api/users/me/avatar", content, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    private static string GetImageContentType(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };
    }

    public async Task RemoveAvatarAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/avatar", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/password", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task SetPasswordAsync(SetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/users/me/password", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task RemovePasswordAsync(RemovePasswordRequest request, CancellationToken cancellationToken = default)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Delete, "api/users/me/password")
        {
            Content = request.ToK7JsonContent(_serializerOptions)
        };
        var response = await HttpClient.SendAsync(msg, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task UpdateEmailAsync(UpdateEmailRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/email", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task DeleteAccountAsync(DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Delete, "api/users/me")
        {
            Content = request.ToK7JsonContent(_serializerOptions)
        };
        var response = await HttpClient.SendAsync(msg, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task RestoreUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/admin/users/{userId}/restore", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<LoginMethodsDto> GetLoginMethodsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<LoginMethodsDto>("api/users/me/login-methods", _serializerOptions, cancellationToken);
        return result!;
    }

    public async Task UnlinkExternalLoginAsync(string provider, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/users/me/login-methods/{Uri.EscapeDataString(provider)}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<TwoFactorStatusDto>("api/users/me/two-factor", _serializerOptions, cancellationToken);
        return result!;
    }

    public async Task<TwoFactorSetupDto> BeginTwoFactorSetupAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync("api/users/me/two-factor/setup", null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return (await response.Content.ReadFromK7JsonAsync<TwoFactorSetupDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task<RecoveryCodesDto> VerifyTwoFactorSetupAsync(VerifyTwoFactorRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/users/me/two-factor/verify", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return (await response.Content.ReadFromK7JsonAsync<RecoveryCodesDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task<RecoveryCodesDto> GenerateTwoFactorRecoveryCodesAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync("api/users/me/two-factor/recovery-codes", null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return (await response.Content.ReadFromK7JsonAsync<RecoveryCodesDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task DisableTwoFactorAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/two-factor", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ToggleUserActiveAsync(Guid userId, bool isActive, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/active", new IsActiveBody(isActive), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserLibraryExclusionsAsync(Guid userId, UpdateUserLibraryExclusionsRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/library-exclusions", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserMediaExclusionsAsync(Guid userId, UpdateUserMediaExclusionsRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/media-exclusions", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> ToggleMediaExclusionAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/users/me/media-exclusions/{mediaId}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromK7JsonAsync<ToggleExclusionResponse>(_serializerOptions, cancellationToken);
        return result?.Excluded ?? false;
    }

    public async Task<List<LiteMediaDto>> GetSelfMediaExclusionsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<LiteMediaDto>>("api/users/me/media-exclusions", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public sealed record ToggleExclusionResponse(bool Excluded);

    public async Task UpdateUserPinAsync(Guid userId, string? pin, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/pin", new PinBody(pin), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> VerifyUserPinAsync(Guid userId, string pin, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/users/{userId}/verify-pin", new PinBody(pin), _serializerOptions, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<string?> GetUserLanguageAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await HttpClient.GetFromK7JsonAsync<UserLanguageResponse>("api/users/me/language", _serializerOptions, cancellationToken);
            return result?.Language;
        }
        catch
        {
            return null;
        }
    }

    public async Task UpdateUserLanguageAsync(string language, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/language", new LanguageBody(language), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteUserLanguageAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/language", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public sealed record UserLanguageResponse(string? Language);

    public async Task<List<ContentRestrictionProfileDto>> GetContentRestrictionProfilesAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/restriction-profiles", cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<List<ContentRestrictionProfileDto>>(_serializerOptions, cancellationToken) ?? [];
    }

    public async Task<Guid> CreateContentRestrictionProfileAsync(CreateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/restriction-profiles", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateContentRestrictionProfileAsync(Guid id, UpdateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/restriction-profiles/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteContentRestrictionProfileAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/restriction-profiles/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task AssignContentRestrictionProfileAsync(Guid userId, Guid? profileId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/restriction-profile", new RestrictionProfileBody(profileId), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateUserAgeRestrictionAsync(Guid userId, UpdateAgeRestrictionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/{userId}/age-restriction", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<RestrictedMediaPreviewDto>> PreviewRestrictedMediasAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<RestrictedMediaPreviewDto>>($"api/restriction-profiles/{profileId}/restricted-medias", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<PaginatedListDto<BackgroundTaskDto>> GetBackgroundTasksAsync(int pageNumber = 1, int pageSize = 20, IReadOnlyCollection<BackgroundTaskStatus>? statuses = null, IReadOnlyCollection<string>? names = null, IReadOnlyCollection<BackgroundTaskTriggeredBy>? triggeredBy = null, string? sortBy = null, bool sortDescending = true, CancellationToken cancellationToken = default)
    {
        var uri = $"api/background-tasks?pageNumber={pageNumber}&pageSize={pageSize}";
        if (statuses is { Count: > 0 })
        {
            foreach (var status in statuses)
            {
                uri += $"&status={status}";
            }
        }
        if (names is { Count: > 0 })
        {
            foreach (var name in names)
            {
                uri += $"&names={Uri.EscapeDataString(name)}";
            }
        }
        if (triggeredBy is { Count: > 0 })
        {
            foreach (var origin in triggeredBy)
            {
                uri += $"&triggeredBy={origin}";
            }
        }
        if (sortBy is not null)
        {
            uri += $"&sortBy={Uri.EscapeDataString(sortBy)}&sortDescending={sortDescending}";
        }
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<BackgroundTaskDto>>(uri, _serializerOptions, cancellationToken) ?? new PaginatedListDto<BackgroundTaskDto>();
    }

    public async Task<BackgroundTaskDto> GetBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<BackgroundTaskDto>($"api/background-tasks/{id}", _serializerOptions, cancellationToken)
            ?? throw new InvalidOperationException("Task not found");
    }

    public async Task DeleteBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/background-tasks/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task CancelBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/background-tasks/{id}/cancel", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<BackgroundTaskSettingsDto> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<BackgroundTaskSettingsDto>("api/admin/background-tasks/settings", _serializerOptions, cancellationToken)
            ?? throw new InvalidOperationException("Settings not found");
    }

    public async Task UpdateSettingsAsync(UpdateBackgroundTaskSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/background-tasks/settings", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<BackgroundTaskSummaryDto> GetSummaryAsync(
        IReadOnlyCollection<BackgroundTaskStatus>? statusFilter = null,
        IReadOnlyCollection<string>? namesFilter = null,
        CancellationToken cancellationToken = default)
    {
        var uri = "api/background-tasks/summary";
        var queryParams = new List<string>();
        if (statusFilter is { Count: > 0 })
            queryParams.AddRange(statusFilter.Select(s => $"statusFilter={s}"));
        if (namesFilter is { Count: > 0 })
            queryParams.AddRange(namesFilter.Select(n => $"namesFilter={Uri.EscapeDataString(n)}"));
        if (queryParams.Count > 0)
            uri += "?" + string.Join("&", queryParams);

        return await HttpClient.GetFromK7JsonAsync<BackgroundTaskSummaryDto>(uri, _serializerOptions, cancellationToken)
            ?? new BackgroundTaskSummaryDto { TotalCount = 0, StatusCounts = [], TaskTypeCounts = [] };
    }

    public async Task<List<LibraryHealthSummaryDto>> GetDiagnosticsSummaryAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<LibraryHealthSummaryDto>>("api/diagnostics/summary", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<PaginatedListDto<DiagnosticItemDto>> GetDiagnosticItemsAsync(Guid? libraryId = null, DiagnosticEntityType? entityType = null, DiagnosticIssue? issue = null, IReadOnlyCollection<DiagnosticIssue>? issues = null, int pageNumber = 1, int pageSize = 20, DiagnosticSeverity? severity = null, string? search = null, bool ignored = false, CancellationToken cancellationToken = default)
    {
        var uri = $"api/diagnostics/items?pageNumber={pageNumber}&pageSize={pageSize}";
        if (libraryId.HasValue)
            uri += $"&libraryId={libraryId.Value}";
        if (entityType.HasValue)
            uri += $"&entityType={entityType.Value}";
        if (severity.HasValue)
            uri += $"&severity={severity.Value}";
        if (!string.IsNullOrWhiteSpace(search))
            uri += $"&search={Uri.EscapeDataString(search.Trim())}";
        if (ignored)
            uri += "&ignored=true";
        // Server binds repeated `issue` as an OR set. Prefer a single explicit issue over a severity set.
        if (issue.HasValue)
            uri += $"&issue={issue.Value}";
        else if (issues is { Count: > 0 })
            foreach (var i in issues)
                uri += $"&issue={i}";
        return await HttpClient.GetFromK7JsonAsync<PaginatedListDto<DiagnosticItemDto>>(uri, _serializerOptions, cancellationToken) ?? new PaginatedListDto<DiagnosticItemDto>();
    }

    public async Task<int> FixDiagnosticItemsAsync(IReadOnlyList<Guid> entityIds, DiagnosticFixAction action, Guid? keepEntityId = null, CancellationToken cancellationToken = default)
    {
        var request = new FixDiagnosticItemsRequest { EntityIds = entityIds, Action = action, KeepEntityId = keepEntityId };
        var response = await HttpClient.PostAsK7JsonAsync("api/diagnostics/fix", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task<DiagnosticsStateDto?> GetDiagnosticsStateAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var uri = "api/diagnostics/state" + (libraryId is { } id ? $"?libraryId={id}" : "");
        using var response = await HttpClient.GetAsync(uri, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<DiagnosticsStateDto>(_serializerOptions, cancellationToken);
    }

    public async Task<DuplicateGroupsDto> GetDuplicateGroupsAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var uri = "api/diagnostics/duplicates" + (libraryId is { } id ? $"?libraryId={id}" : "");
        return await HttpClient.GetFromK7JsonAsync<DuplicateGroupsDto>(uri, _serializerOptions, cancellationToken)
            ?? new DuplicateGroupsDto { TotalCount = 0, Groups = [] };
    }

    public async Task<int> QueueDiagnosticFixesAsync(DiagnosticIssue issue, Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var request = new QueueDiagnosticFixesRequest { Issue = issue, LibraryId = libraryId };
        var response = await HttpClient.PostAsK7JsonAsync(
            "api/diagnostics/queue-fixes", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task<int> IgnoreDiagnosticItemsAsync(IgnoreDiagnosticItemsRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/diagnostics/ignore", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<int>(_serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetSelfLibraryExclusionsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<Guid>>("api/users/me/preferences/library-exclusions", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task UpdateSelfLibraryExclusionsAsync(UpdateSelfLibraryExclusionsRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/library-exclusions", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<HomeLayoutDto> GetHomeLayoutAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<HomeLayoutDto>("api/users/me/preferences/home-layout", _serializerOptions, cancellationToken);
        return result!;
    }

    public async Task UpdateHomeLayoutAsync(HomeLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/home-layout", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetHomeLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/home-layout", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<HomeLayoutDto?> GetServerHomeLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/home-layout", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<HomeLayoutDto>(_serializerOptions, cancellationToken);
    }

    public async Task<HomeLayoutDto> GetEffectiveServerHomeLayoutAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<HomeLayoutDto>("api/server/preferences/home-layout/effective", _serializerOptions, cancellationToken);
        return result ?? new HomeLayoutDto { Rows = [] };
    }

    public async Task UpdateServerHomeLayoutAsync(HomeLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/home-layout", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerHomeLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/home-layout", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<CustomNavLayoutDto> GetCustomNavLayoutAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<CustomNavLayoutDto>("api/users/me/preferences/custom-nav", _serializerOptions, cancellationToken);
        return result ?? CustomNavLayoutDto.Disabled();
    }

    public async Task UpdateCustomNavLayoutAsync(CustomNavLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/custom-nav", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetCustomNavLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/custom-nav", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadCustomNavCoverAsync(
        Guid itemId,
        Stream? stream = null,
        string? fileName = null,
        Guid? sourcePictureId = null,
        Guid? replacePictureId = null,
        CancellationToken cancellationToken = default)
    {
        var query = $"itemId={itemId}";
        if (sourcePictureId is { } sourceId)
            query += $"&sourcePictureId={sourceId}";
        if (replacePictureId is { } replaceId)
            query += $"&replacePictureId={replaceId}";

        HttpResponseMessage response;
        if (stream is not null && fileName is not null)
        {
            using var content = new MultipartFormDataContent();
            content.Add(new StreamContent(stream), "file", fileName);
            response = await HttpClient.PostAsync(
                $"api/users/me/preferences/custom-nav/covers?{query}",
                content,
                cancellationToken);
        }
        else
        {
            response = await HttpClient.PostAsync(
                $"api/users/me/preferences/custom-nav/covers?{query}",
                null,
                cancellationToken);
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<CustomNavLayoutDto?> GetServerCustomNavLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/custom-nav", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<CustomNavLayoutDto>(_serializerOptions, cancellationToken);
    }

    public async Task<CustomNavLayoutDto> GetEffectiveServerCustomNavLayoutAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<CustomNavLayoutDto>("api/server/preferences/custom-nav/effective", _serializerOptions, cancellationToken);
        return result ?? CustomNavLayoutDto.Disabled();
    }

    public async Task UpdateServerCustomNavLayoutAsync(CustomNavLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/custom-nav", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerCustomNavLayoutAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/custom-nav", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<CardPageLayoutDto> GetCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<CardPageLayoutDto>($"api/users/me/preferences/card-pages/{page}", _serializerOptions, cancellationToken);
        return result ?? new CardPageLayoutDto();
    }

    public async Task UpdateCardPageLayoutAsync(CardPage page, CardPageLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/users/me/preferences/card-pages/{page}", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/users/me/preferences/card-pages/{page}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<CardPageLayoutDto?> GetServerCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/server/preferences/card-pages/{page}", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<CardPageLayoutDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerCardPageLayoutAsync(CardPage page, CardPageLayoutDto layout, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/server/preferences/card-pages/{page}", layout, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/server/preferences/card-pages/{page}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<MediaSegmentDto>> GetMediaSegmentsAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<MediaSegmentDto>>($"api/medias/{mediaId}/segments", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task DetectMediaSegmentsAsync(Guid seasonId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/medias/{seasonId}/detect-segments", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public string? GetMediaThemeSongUrl(Guid mediaId) =>
        GetAbsoluteUri($"api/medias/{mediaId}/theme")?.AbsoluteUri;

    public async Task<List<LiteMediaDto>> GetSimilarMediaAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<LiteMediaDto>>($"api/medias/{mediaId}/similar", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task<MediaSuggestionsDto> GetMediaSuggestionsAsync(Guid mediaId, bool similar = true, bool samePerson = true, CancellationToken cancellationToken = default)
    {
        var url = $"api/medias/{mediaId}/suggestions?similar={(similar ? "true" : "false")}&samePerson={(samePerson ? "true" : "false")}";
        var result = await HttpClient.GetFromK7JsonAsync<MediaSuggestionsDto>(url, _serializerOptions, cancellationToken);
        return result ?? new MediaSuggestionsDto();
    }

    public async Task<IReadOnlyList<LiteMusicTrackDto>> GetArtistTopTracksAsync(Guid artistId, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<LiteMusicTrackDto>>($"api/medias/{artistId}/top-tracks", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task<IReadOnlyList<LiteMusicArtistDto>> GetSimilarMusicArtistsAsync(Guid artistId, int count = 12, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<LiteMusicArtistDto>>(
            $"api/medias/{artistId}/similar-artists?count={count}",
            _serializerOptions,
            cancellationToken);
        return result ?? [];
    }

    public async Task<IReadOnlyList<PlayedMusicTrackDto>> GetTopMusicTracksAsync(Guid[]? libraryIds = null, int count = 20, CancellationToken cancellationToken = default)
    {
        var query = new List<string> { $"count={count}" };
        if (libraryIds is { Length: > 0 })
            query.AddRange(libraryIds.Select(id => $"libraryIds={id}"));

        var uri = $"api/music/top-tracks?{string.Join('&', query)}";
        var result = await HttpClient.GetFromK7JsonAsync<List<PlayedMusicTrackDto>>(uri, _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task<MusicHitParadeDto?> GetMusicHitParadeAsync(
        string period = MusicHitParadePeriods.All,
        string scope = MusicHitParadeScopes.Personal,
        int count = 50,
        DateTime? from = null,
        DateTime? to = null,
        int? year = null,
        int? month = null,
        string? season = null,
        CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string>
        {
            $"period={Uri.EscapeDataString(period)}",
            $"scope={Uri.EscapeDataString(scope)}",
            $"count={count}"
        };
        if (from is not null) queryParams.Add($"from={from.Value:O}");
        if (to is not null) queryParams.Add($"to={to.Value:O}");
        if (year is not null) queryParams.Add($"year={year.Value}");
        if (month is not null) queryParams.Add($"month={month.Value}");
        if (season is not null) queryParams.Add($"season={Uri.EscapeDataString(season)}");

        var url = $"api/music/hit-parade?{string.Join("&", queryParams)}";
        return await HttpClient.GetFromK7JsonAsync<MusicHitParadeDto>(url, _serializerOptions, cancellationToken);
    }

    public async Task<List<PersonKnownForItemDto>> GetPersonKnownForAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<PersonKnownForItemDto>>($"api/persons/{personId}/known-for", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public async Task<ServerFeatureFlagsDto> GetServerFeatureFlagsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<ServerFeatureFlagsDto>("api/server/preferences/feature-flags", _serializerOptions, cancellationToken);
        return result ?? new ServerFeatureFlagsDto();
    }

    public async Task UpdateServerFeatureFlagsAsync(ServerFeatureFlagsDto flags, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/feature-flags", flags, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<MusicIntelligenceStatusDto> GetMusicIntelligenceStatusAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<MusicIntelligenceStatusDto>("api/server/music-intelligence/status", _serializerOptions, cancellationToken);
        return result ?? new MusicIntelligenceStatusDto();
    }

    // IFederationService

    public async Task<List<PeerServerDto>> GetPeerServersAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<PeerServerDto>>("api/federation/peers", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<List<PeerRequestDto>> GetPeerRequestsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<PeerRequestDto>>("api/federation/peers/requests", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task RequestPeerAsync(string remoteUrl, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/federation/peers/request", new RemoteUrlBody(remoteUrl), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task AcceptPeerAsync(Guid requestId, IReadOnlyList<Guid> sharedLibraryIds, bool autoShareNewLibraries = false, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/federation/peers/requests/{requestId}/accept", new AcceptPeerBody(sharedLibraryIds, autoShareNewLibraries), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RejectPeerAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/federation/peers/requests/{requestId}/reject", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdatePeerAsync(Guid peerId, UpdatePeerRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/federation/peers/{peerId}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> TestPeerAsync(Guid peerId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/federation/peers/{peerId}/test", null, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return false;

        var result = await response.Content.ReadFromK7JsonAsync<TestPeerResponse>(_serializerOptions, cancellationToken);
        return result?.Reachable ?? false;
    }

    public async Task RevokePeerAsync(Guid peerId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/federation/peers/{peerId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task SyncPeerAsync(Guid peerId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/federation/peers/{peerId}/sync", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<PeerShareAgreementDto>> DiscoverPeerLibrariesAsync(Guid peerId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/federation/peers/{peerId}/discover-libraries", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<List<PeerShareAgreementDto>>(_serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IndexedFileDto?> GetRemoteFileDetailsAsync(Guid remoteFileId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/remote-indexed-files/{remoteFileId}/details", cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;
        return await response.Content.ReadFromK7JsonAsync<IndexedFileDto>(_serializerOptions, cancellationToken);
    }

    public async Task<GeneralPreferencesDto> GetEffectiveGeneralPreferencesAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<GeneralPreferencesDto>("api/users/me/preferences/general", _serializerOptions, cancellationToken);
        return result ?? new GeneralPreferencesDto();
    }

    public async Task UpdateUserGeneralPreferencesAsync(GeneralPreferencesDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/general", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserGeneralPreferencesAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/general", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<K7.Shared.Theming.AppearancePreferencesDto> GetAppearancePreferencesAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<K7.Shared.Theming.AppearancePreferencesDto>("api/users/me/preferences/appearance", _serializerOptions, cancellationToken);
        return result ?? new K7.Shared.Theming.AppearancePreferencesDto();
    }

    public async Task UpdateAppearancePreferencesAsync(K7.Shared.Theming.AppearancePreferencesDto preferences, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/appearance", preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetAppearancePreferencesAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/appearance", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VideoPlayerSettingsDto?> GetServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/video-player", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<VideoPlayerSettingsDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerVideoPlayerSettingsAsync(VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/video-player", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/video-player", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<AudioPlayerSettingsDto?> GetServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/audio-player", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<AudioPlayerSettingsDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/audio-player", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/audio-player", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VideoPlayerSettingsDto> GetEffectiveVideoPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<VideoPlayerSettingsDto>("api/users/me/preferences/video-player", _serializerOptions, cancellationToken);
        return result ?? new VideoPlayerSettingsDto();
    }

    public async Task UpdateUserVideoPlayerSettingsAsync(VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/video-player", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserVideoPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/video-player", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<AudioPlayerSettingsDto> GetEffectiveAudioPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<AudioPlayerSettingsDto>(
            "api/users/me/preferences/audio-player", _serializerOptions, cancellationToken);
        return result ?? new AudioPlayerSettingsDto();
    }

    public async Task UpdateUserAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/audio-player", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserAudioPlayerSettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/audio-player", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<VideoPlaybackPolicySettingsDto>(
            "api/users/me/preferences/video-playback-policy", _serializerOptions, cancellationToken);
        return result ?? new VideoPlaybackPolicySettingsDto();
    }

    public async Task UpdateUserVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/video-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/video-playback-policy", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<AudioPlaybackPolicySettingsDto>(
            "api/users/me/preferences/audio-playback-policy", _serializerOptions, cancellationToken);
        return result ?? new AudioPlaybackPolicySettingsDto();
    }

    public async Task UpdateUserAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/audio-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/users/me/preferences/audio-playback-policy", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<TrackSelectionPreferencesDto> GetEffectiveTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/users/me/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/users/me/preferences/track-selection";
        var result = await HttpClient.GetFromK7JsonAsync<TrackSelectionPreferencesDto>(url, _serializerOptions, cancellationToken);
        return result ?? new TrackSelectionPreferencesDto();
    }

    public async Task UpdateUserTrackSelectionPreferencesAsync(TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/users/me/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/users/me/preferences/track-selection";
        var response = await HttpClient.PutAsK7JsonAsync(url, preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetUserTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/users/me/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/users/me/preferences/track-selection";
        var response = await HttpClient.DeleteAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpsertLastVideoTrackSelectionAsync(
        Guid mediaId,
        LastVideoTrackSelectionDto selection,
        CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/users/me/last-video-track-selection/{mediaId}",
            selection,
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> PatchUserSettingsAsync(string section, SettingsPatchDto patch, Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/users/me/preferences/{section}?libraryId={libraryId.Value}"
            : $"api/users/me/preferences/{section}";
        var response = await HttpClient.PatchAsync(url, patch.ToK7JsonContent(_serializerOptions), cancellationToken);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed)
            return false;

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<List<SettingOverrideDto>?> GetSettingOverridesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await HttpClient.GetFromK7JsonAsync<List<SettingOverrideDto>>(
                "api/users/me/preferences/overrides", _serializerOptions, cancellationToken) ?? [];
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed)
        {
            return null;
        }
    }

    public async Task<List<SettingOverrideDto>> GetUserSettingOverridesAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<SettingOverrideDto>>(
            $"api/users/{userId}/preferences/overrides", _serializerOptions, cancellationToken) ?? [];

    public async Task<bool> UserSettingExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        var url = $"api/users/me/settings/exists?key={Uri.EscapeDataString(key)}";
        var result = await HttpClient.GetFromK7JsonAsync<SettingExistsResponse>(url, _serializerOptions, cancellationToken);
        return result?.Exists ?? false;
    }

    public async Task<SyncPlayPreferencesDto> GetSyncPlayPreferencesAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<SyncPlayPreferencesDto>("api/users/me/preferences/syncplay", _serializerOptions, cancellationToken);
        return result ?? new SyncPlayPreferencesDto();
    }

    public async Task UpdateSyncPlayPreferencesAsync(SyncPlayPreferencesDto preferences, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/syncplay", preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<SharedProfilePreferencesDto> GetSharedProfilePreferencesAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<SharedProfilePreferencesDto>("api/users/me/preferences/shared-profiles", _serializerOptions, cancellationToken);
        return result ?? new SharedProfilePreferencesDto();
    }

    public async Task UpdateSharedProfilePreferencesAsync(SharedProfilePreferencesDto preferences, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/preferences/shared-profiles", preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<TrackSelectionPreferencesDto?> GetServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/server/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/server/preferences/track-selection";
        var response = await HttpClient.GetAsync(url, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<TrackSelectionPreferencesDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerTrackSelectionPreferencesAsync(TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/server/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/server/preferences/track-selection";
        var response = await HttpClient.PutAsK7JsonAsync(url, preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default)
    {
        var url = libraryId.HasValue
            ? $"api/server/preferences/track-selection?libraryId={libraryId.Value}"
            : "api/server/preferences/track-selection";
        var response = await HttpClient.DeleteAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VideoPlaybackPolicySettingsDto?> GetServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/video-playback-policy", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<VideoPlaybackPolicySettingsDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/video-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/video-playback-policy", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<AudioPlaybackPolicySettingsDto?> GetServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/server/preferences/audio-playback-policy", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<AudioPlaybackPolicySettingsDto>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateServerAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/server/preferences/audio-playback-policy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/server/preferences/audio-playback-policy", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    // IDownloadService

    public async Task<DownloadDto> PrepareDownloadAsync(PrepareDownloadRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/downloads/prepare", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<DownloadDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task<DownloadDto> GetDownloadAsync(Guid downloadId, CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<DownloadDto>($"api/downloads/{downloadId}", _serializerOptions, cancellationToken))!;
    }

    public async Task DeleteDownloadAsync(Guid downloadId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/downloads/{downloadId}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public string GetDownloadFileUrl(Guid downloadId)
    {
        return $"api/downloads/{downloadId}/file";
    }

    public async Task<List<NotificationRuleDto>> GetNotificationRulesAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<NotificationRuleDto>>("api/notifications/rules", _serializerOptions, cancellationToken))!;
    }

    public async Task<NotificationRuleDto> GetNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<NotificationRuleDto>($"api/notifications/rules/{id}", _serializerOptions, cancellationToken))!;
    }

    public async Task<Guid> CreateNotificationRuleAsync(CreateNotificationRuleRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/notifications/rules", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateNotificationRuleAsync(Guid id, UpdateNotificationRuleRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/notifications/rules/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/notifications/rules/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<TestNotificationRuleResponse> TestNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/notifications/rules/{id}/test", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<TestNotificationRuleResponse>(_serializerOptions, cancellationToken))!;
    }

    public async Task<List<NotificationEventDescriptorDto>> GetAvailableEventsAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<NotificationEventDescriptorDto>>("api/notifications/events", _serializerOptions, cancellationToken))!;
    }

    public async Task<List<NotificationWebhookPresetDto>> GetWebhookPresetsAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<NotificationWebhookPresetDto>>("api/notifications/presets", _serializerOptions, cancellationToken))!;
    }

    public sealed record EphemeralTokenResponse(string Token);
    public sealed record TestPeerResponse(bool Reachable);

    // IApiKeyAdminService

    public async Task<List<ApiKeyDto>> GetApiKeysAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<ApiKeyDto>>("api/admin/api-keys", _serializerOptions, cancellationToken))!;
    }

    public async Task<CreateApiKeyResponse> CreateApiKeyAsync(string name, ApiKeyScope scope, DateTime? expiresAt = null, CancellationToken cancellationToken = default)
    {
        var request = new CreateApiKeyBody(name, scope, expiresAt);
        var response = await HttpClient.PostAsK7JsonAsync("api/admin/api-keys", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<CreateApiKeyResponse>(_serializerOptions, cancellationToken))!;
    }

    public async Task RevokeApiKeyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/admin/api-keys/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    // IClientAppPasswordUserService

    public async Task<List<ClientAppPasswordDto>> GetClientAppPasswordsAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<ClientAppPasswordDto>>("api/users/me/client-app-passwords", _serializerOptions, cancellationToken))!;
    }

    public async Task<CreateClientAppPasswordResponse> CreateClientAppPasswordAsync(string name, CancellationToken cancellationToken = default)
    {
        var request = new NameBody(name);
        var response = await HttpClient.PostAsK7JsonAsync("api/users/me/client-app-passwords", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<CreateClientAppPasswordResponse>(_serializerOptions, cancellationToken))!;
    }

    public async Task RevokeClientAppPasswordAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/users/me/client-app-passwords/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    // ITranscodeAdminService

    async Task<TranscodeSettingsDto> ITranscodeAdminService.GetSettingsAsync(CancellationToken cancellationToken)
    {
        return (await HttpClient.GetFromK7JsonAsync<TranscodeSettingsDto>("api/admin/transcode/settings", _serializerOptions, cancellationToken))!;
    }

    async Task ITranscodeAdminService.UpdateSettingsAsync(TranscodeSettingsDto settings, CancellationToken cancellationToken)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/transcode/settings", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    async Task<FfmpegCapabilitiesDto> ITranscodeAdminService.GetCapabilitiesAsync(CancellationToken cancellationToken)
    {
        return (await HttpClient.GetFromK7JsonAsync<FfmpegCapabilitiesDto>("api/admin/transcode/capabilities", _serializerOptions, cancellationToken))!;
    }

    async Task<FfmpegTranscodeTestResultDto> ITranscodeAdminService.TestEncoderAsync(CancellationToken cancellationToken)
    {
        var response = await HttpClient.PostAsync("api/admin/transcode/test", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<FfmpegTranscodeTestResultDto>(_serializerOptions, cancellationToken))!;
    }

    // IMusicIntelligenceAdminService

    async Task<MusicIntelligenceSettingsDto> IMusicIntelligenceAdminService.GetSettingsAsync(CancellationToken cancellationToken)
    {
        return (await HttpClient.GetFromK7JsonAsync<MusicIntelligenceSettingsDto>("api/admin/music-intelligence", _serializerOptions, cancellationToken))!;
    }

    async Task<ScrobblingSettingsDto> IScrobblingAdminService.GetSettingsAsync(CancellationToken cancellationToken)
    {
        return (await HttpClient.GetFromK7JsonAsync<ScrobblingSettingsDto>("api/admin/scrobbling", _serializerOptions, cancellationToken))!;
    }

    async Task IScrobblingAdminService.UpdateSettingsAsync(ScrobblingSettingsDto settings, CancellationToken cancellationToken)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/scrobbling", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<UserScrobblerAccountDto>> GetAccountsAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<UserScrobblerAccountDto>>("api/scrobbling/accounts", _serializerOptions, cancellationToken))!;
    }

    public async Task<ScrobblingAvailabilityDto> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<ScrobblingAvailabilityDto>("api/scrobbling/availability", _serializerOptions, cancellationToken))!;
    }

    public async Task<Guid> CreateAccountAsync(CreateUserScrobblerAccountRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/scrobbling/accounts", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task UpdateAccountAsync(Guid id, UpdateUserScrobblerAccountRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/scrobbling/accounts/{id}", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAccountAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/scrobbling/accounts/{id}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<ScrobbleTestResultDto> TestAccountAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/scrobbling/accounts/{id}/test", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<ScrobbleTestResultDto>(_serializerOptions, cancellationToken))!;
    }

    async Task<List<ScrobbleWebhookPresetDto>> IScrobblingUserService.GetWebhookPresetsAsync(CancellationToken cancellationToken)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<ScrobbleWebhookPresetDto>>("api/scrobbling/presets", _serializerOptions, cancellationToken))!;
    }

    public async Task<LastFmAuthStartDto> StartLastFmAuthAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync("api/scrobbling/lastfm/start", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<LastFmAuthStartDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task<Guid> CompleteLastFmAuthAsync(
        string token,
        IReadOnlyList<string>? mediaTypes = null,
        CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            "api/scrobbling/lastfm/complete",
            new LastFmCompleteBody(token, mediaTypes),
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<TraktDeviceStartDto> StartTraktDeviceAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync("api/scrobbling/trakt/start", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<TraktDeviceStartDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task<Guid?> PollTraktDeviceAsync(
        string deviceCode,
        IReadOnlyList<string>? mediaTypes = null,
        string? displayName = null,
        CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            "api/scrobbling/trakt/poll",
            new TraktPollBody(deviceCode, mediaTypes, displayName),
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid?>(_serializerOptions, cancellationToken);
    }

    async Task IMusicIntelligenceAdminService.UpdateSettingsAsync(MusicIntelligenceSettingsDto settings, CancellationToken cancellationToken)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/music-intelligence", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    async Task<MusicIntelligenceConnectionResultDto> IMusicIntelligenceAdminService.TestConnectionAsync(
        MusicIntelligenceSettingsDto? draftSettings,
        CancellationToken cancellationToken)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            "api/admin/music-intelligence/test",
            draftSettings,
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<MusicIntelligenceConnectionResultDto>(_serializerOptions, cancellationToken))!;
    }

    // IMusicIntelligenceClientService

    public async Task<List<MusicIntelligenceTrackMatchDto>> GetSimilarTracksAsync(Guid trackId, int count = 20, CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<MusicIntelligenceTrackMatchDto>>($"api/tracks/{trackId}/similar?count={count}", _serializerOptions, cancellationToken))!;
    }

    public async Task<List<Guid>> GetSonicPathAsync(Guid fromId, Guid toId, CancellationToken cancellationToken = default)
    {
        return (await HttpClient.GetFromK7JsonAsync<List<Guid>>($"api/tracks/sonic-path?from={fromId}&to={toId}", _serializerOptions, cancellationToken))!;
    }

    public async Task<List<MusicIntelligenceTrackMatchDto>> GetSuggestionsAsync(IEnumerable<Guid> recentTrackIds, int count = 20, CancellationToken cancellationToken = default)
    {
        var ids = string.Join(",", recentTrackIds);
        return (await HttpClient.GetFromK7JsonAsync<List<MusicIntelligenceTrackMatchDto>>($"api/tracks/suggestions?recentIds={ids}&count={count}", _serializerOptions, cancellationToken))!;
    }

    public async Task<List<Guid>> CreateSmartPlaylistAsync(string prompt, int count = 30, CancellationToken cancellationToken = default)
    {
        var request = new SmartPlaylistBody(prompt, count);
        var response = await HttpClient.PostAsK7JsonAsync("api/playlists/ai-generate", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<List<Guid>>(_serializerOptions, cancellationToken))!;
    }

    public async Task<List<Guid>> SearchTracksBySonicTextAsync(string query, int count = 50, CancellationToken cancellationToken = default)
    {
        var request = new MusicIntelligenceSearchRequest { Query = query, Count = count };
        var response = await HttpClient.PostAsK7JsonAsync("api/music-intelligence/search/sonic", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<List<Guid>>(_serializerOptions, cancellationToken))!;
    }

    public async Task<List<Guid>> SearchTracksByLyricsAsync(string query, int count = 50, CancellationToken cancellationToken = default)
    {
        var request = new MusicIntelligenceSearchRequest { Query = query, Count = count };
        var response = await HttpClient.PostAsK7JsonAsync("api/music-intelligence/search/lyrics", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<List<Guid>>(_serializerOptions, cancellationToken))!;
    }

    public async Task<IReadOnlyList<MediaReviewDto>> GetMediaReviewsAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<MediaReviewDto>>($"api/medias/{mediaId}/reviews", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedReviewDto>> GetFederatedMediaReviewsAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederatedReviewDto>>($"api/medias/{mediaId}/federated-reviews", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task UpsertMediaReviewAsync(Guid mediaId, UpsertMediaReviewRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/medias/{mediaId}/review", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<FederationPrivacySettingsDto> GetFederationPrivacyAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<FederationPrivacySettingsDto>("api/users/me/federation-privacy", _serializerOptions, cancellationToken)
            ?? new FederationPrivacySettingsDto();
    }

    public async Task UpdateFederationPrivacyAsync(FederationPrivacySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/federation-privacy", settings, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<ReviewPreferencesDto> GetReviewPreferencesAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<ReviewPreferencesDto>("api/users/me/review-preferences", _serializerOptions, cancellationToken)
            ?? new ReviewPreferencesDto();
    }

    public async Task UpdateReviewPreferencesAsync(ReviewPreferencesDto preferences, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/users/me/review-preferences", preferences, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<FederationSocialPolicyDto> GetFederationSocialPolicyAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<FederationSocialPolicyDto>("api/admin/federation/social-policy", _serializerOptions, cancellationToken)
            ?? new FederationSocialPolicyDto();
    }

    public async Task UpdateFederationSocialPolicyAsync(FederationSocialPolicyDto policy, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/federation/social-policy", policy, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<FederationGrantTargetDto>> GetFederationGrantTargetsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederationGrantTargetDto>>("api/users/me/federation-privacy/grant-targets", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedCollectionViewDto>> GetFederatedCollectionsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederatedCollectionViewDto>>("api/federation/social/collections", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedPlaylistViewDto>> GetFederatedPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederatedPlaylistViewDto>>("api/federation/social/playlists", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedDynamicPlaylistViewDto>> GetFederatedDynamicPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederatedDynamicPlaylistViewDto>>("api/federation/social/dynamic-playlists", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedPlaybackHistoryViewDto>> GetFederatedPlaybackHistoryAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<FederatedPlaybackHistoryViewDto>>("api/federation/social/playback-history", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<SocialUserReviewViewDto>> GetMyMediaReviewsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<SocialUserReviewViewDto>>("api/users/me/reviews", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<int> GetMyMediaReviewCountAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<int>("api/users/me/reviews/count", _serializerOptions, cancellationToken);
    }

    public async Task<MyMediaReviewStateDto?> GetMyMediaReviewAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/medias/{mediaId}/review/me", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<MyMediaReviewStateDto>(_serializerOptions, cancellationToken);
    }

    public async Task DeleteMediaReviewAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/medias/{mediaId}/review", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<SocialUserDirectoryEntryDto>> GetSocialUserDirectoryAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<SocialUserDirectoryEntryDto>>("api/users/social/directory", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<SocialUserProfileDto?> GetLocalUserProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<SocialUserProfileDto>($"api/users/{userId}/social-profile", _serializerOptions, cancellationToken);
    }

    public async Task<SocialUserProfileDto?> GetFederatedUserProfileAsync(Guid peerServerId, Guid originUserId, CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<SocialUserProfileDto>(
            $"api/federation/peers/{peerServerId}/users/{originUserId}/social-profile", _serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<SharedCollectionBrowseDto>> GetSharedCollectionsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<SharedCollectionBrowseDto>>("api/users/me/shared-collections", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<SharedPlaylistBrowseDto>> GetSharedPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<List<SharedPlaylistBrowseDto>>("api/users/me/shared-playlists", _serializerOptions, cancellationToken) ?? [];
    }

    public async Task<Guid> CopyFederatedPlaylistAsync(Guid peerServerId, Guid originUserId, Guid playlistId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync(
            $"api/federation/peers/{peerServerId}/users/{originUserId}/playlists/{playlistId}/copy",
            null,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<SocialDiscoveryStateDto> GetSocialDiscoveryStateAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromK7JsonAsync<SocialDiscoveryStateDto>("api/users/social/discovery", _serializerOptions, cancellationToken)
            ?? new SocialDiscoveryStateDto();
    }

    public sealed record SettingExistsResponse(bool Exists);
}
