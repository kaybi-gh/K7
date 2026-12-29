using K7.Shared.Json;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    public async Task<DiscoveryAvailabilityDto> GetDiscoveryAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync("api/discovery/availability", cancellationToken);
        // An account the server refuses has nothing switched on. Anything else (the server
        // down or restarting, a session being renewed) is a failure: answering "all off" would
        // make pages hide their entries and remember it.
        if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.NotFound)
            return new DiscoveryAvailabilityDto();

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromK7JsonAsync<DiscoveryAvailabilityDto>(_serializerOptions, cancellationToken)
            ?? new DiscoveryAvailabilityDto();
    }

    public async Task<DiscoveryCardDto> GetDiscoveryCardAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<DiscoveryCardDto>("api/discovery/card", _serializerOptions, cancellationToken) ?? new();

    public async Task UpdateDiscoveryCardAsync(UpdateDiscoveryCardRequest card, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/discovery/card", card, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Guid> UploadDiscoveryCardPictureAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var response = await HttpClient.PostAsync("api/discovery/card/picture", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<DiscoveryRowDto>> GetDiscoveryRowsAsync(MediaType mediaType, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<DiscoveryRowDto>>(
            $"api/discovery/rows?mediaType={mediaType}", _serializerOptions, cancellationToken) ?? [];

    public async Task<IReadOnlyList<DiscoveryRowDto>> GetMusicDiscoveryRowsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<DiscoveryRowDto>>("api/discovery/music-rows", _serializerOptions, cancellationToken) ?? [];

    public async Task<IReadOnlyList<ExternalTitleDto>> SearchExternalTitlesAsync(string query, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<ExternalTitleDto>>(
            $"api/discovery/search?q={Uri.EscapeDataString(query)}", _serializerOptions, cancellationToken) ?? [];

    public async Task<IReadOnlyList<ExternalTitleDto>> SearchExternalMusicAsync(string query, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<ExternalTitleDto>>(
            $"api/discovery/search?music=true&q={Uri.EscapeDataString(query)}", _serializerOptions, cancellationToken) ?? [];

    public async Task<ExternalBrowsePageDto> BrowseExternalTitlesAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default)
    {
        var query = new List<string>
        {
            $"period={request.Period}",
            $"sort={request.Sort}",
            $"descending={(request.Descending ? "true" : "false")}",
            $"page={request.Page.ToString(CultureInfo.InvariantCulture)}"
        };
        if (!string.IsNullOrWhiteSpace(request.GenreId))
            query.Add($"genre={Uri.EscapeDataString(request.GenreId)}");
        if (request.Year is { } year)
            query.Add($"year={year.ToString(CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(request.ReleaseKind))
            query.Add($"kind={Uri.EscapeDataString(request.ReleaseKind)}");
        if (request.Decade is { } decade)
            query.Add($"decade={decade.ToString(CultureInfo.InvariantCulture)}");

        return await HttpClient.GetFromK7JsonAsync<ExternalBrowsePageDto>(
            $"api/discovery/browse/{request.MediaType}?{string.Join('&', query)}", _serializerOptions, cancellationToken)
            ?? new ExternalBrowsePageDto { Page = request.Page };
    }

    public async Task<IReadOnlyList<ExternalGenreDto>> GetExternalGenresAsync(MediaType mediaType, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<ExternalGenreDto>>($"api/discovery/genres/{mediaType}", _serializerOptions, cancellationToken) ?? [];

    public async Task<ExternalTitleDetailsDto?> GetExternalTitleAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync(TitlePath("api/discovery/titles", mediaType, externalId), cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            return null;

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<ExternalTitleDetailsDto>(_serializerOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitleDto>> GetSerieLinkedMoviesAsync(Guid serieId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/discovery/series/{serieId}/linked-movies", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            return [];

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<List<ExternalTitleDto>>(_serializerOptions, cancellationToken) ?? [];
    }

    public async Task<ExternalPersonDto?> GetExternalPersonAsync(string externalId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/discovery/persons/{Uri.EscapeDataString(externalId)}", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            return null;

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<ExternalPersonDto>(_serializerOptions, cancellationToken);
    }

    public async Task<ExternalAlbumPreviewsDto> GetAlbumPreviewsAsync(string externalId, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<ExternalAlbumPreviewsDto>(
            $"api/discovery/albums/{Uri.EscapeDataString(externalId)}/previews", _serializerOptions, cancellationToken)
        ?? new ExternalAlbumPreviewsDto();

    public async Task<IReadOnlyList<MediaRequestDto>> GetMyMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<MediaRequestDto>>("api/users/me/media-requests", _serializerOptions, cancellationToken) ?? [];

    public async Task<MediaRequestNewsDto> GetMyMediaRequestNewsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<MediaRequestNewsDto>("api/users/me/media-requests/news", _serializerOptions, cancellationToken)
        ?? new MediaRequestNewsDto();

    public async Task MarkMyMediaRequestsSeenAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync("api/users/me/media-requests/seen", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<MediaRequestProgressDto?> GetMediaRequestProgressAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/media-requests/{requestId}/progress", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound)
            return null;

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<MediaRequestProgressDto>(_serializerOptions, cancellationToken);
    }

    public async Task<MediaRequestResult> CreateMediaRequestAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        // A JSON null, not an empty body: a body-less POST can reach the server without a content
        // type, which the JSON binding of the endpoint refused.
        var response = await HttpClient.PostAsync(
            TitlePath("api/media-requests", mediaType, externalId),
            ((MediaRequestOptions?)null).ToK7JsonContent(_serializerOptions),
            cancellationToken);
        return await ReadMediaRequestResultAsync(response, cancellationToken);
    }

    public async Task<MediaRequestResult> CreateMediaRequestAsync(
        MediaType mediaType, string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            TitlePath("api/media-requests", mediaType, externalId), options, _serializerOptions, cancellationToken);
        return await ReadMediaRequestResultAsync(response, cancellationToken);
    }

    public async Task<MediaRequestResult> CreateArtistRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            TitlePath("api/media-requests", MediaType.MusicArtist, externalId), options, _serializerOptions, cancellationToken);
        return await ReadMediaRequestResultAsync(response, cancellationToken);
    }

    public async Task<MediaRequestResult> JoinMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/media-requests/{requestId}/join", content: null, cancellationToken);
        return await ReadMediaRequestResultAsync(response, cancellationToken);
    }

    public async Task<MediaRequestResult> CreateSerieRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            TitlePath("api/media-requests", MediaType.Serie, externalId), options, _serializerOptions, cancellationToken);
        return await ReadMediaRequestResultAsync(response, cancellationToken);
    }

    public async Task<DestinationProfilesDto?> GetDestinationProfilesAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/media-requests/destinations/{libraryId}/profiles", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            return null;

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<DestinationProfilesDto>(_serializerOptions, cancellationToken);
    }

    public async Task<SerieRequestOptionsDto?> GetSerieRequestOptionsAsync(Guid serieId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetAsync($"api/media-requests/series/{serieId}/options", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            return null;

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<SerieRequestOptionsDto>(_serializerOptions, cancellationToken);
    }

    public async Task<SerieFollowResult> FollowSerieAsync(string externalId, SerieFollowRequest follow, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            $"api/media-requests/series/{Uri.EscapeDataString(externalId)}/follows", follow, _serializerOptions, cancellationToken);
        if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Forbidden)
        {
            var (code, diagnostic) = await ReadRefusalAsync(response, cancellationToken);
            return new SerieFollowResult(null, code, diagnostic);
        }

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return new SerieFollowResult(
            await response.Content.ReadFromK7JsonAsync<List<SerieFollowDto>>(_serializerOptions, cancellationToken) ?? [], null);
    }

    public async Task StopSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/media-requests/series/follows/{followId}", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task ApproveSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/admin/media-requests/series-follows/{followId}/approve", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task DeleteMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/media-requests/{requestId}", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task UnfollowArtistAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/media-requests/{requestId}/follow", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<AdminMediaRequestsDto> GetAdminMediaRequestsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<AdminMediaRequestsDto>("api/admin/media-requests", _serializerOptions, cancellationToken)
            ?? new AdminMediaRequestsDto();

    public async Task ApproveMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/admin/media-requests/{requestId}/approve", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task ApproveMediaRequestAsync(Guid requestId, ApproveMediaRequestRequest changes, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync($"api/admin/media-requests/{requestId}/approve", changes, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task DeclineMediaRequestAsync(Guid requestId, string? reason, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            $"api/admin/media-requests/{requestId}/decline",
            new DeclineMediaRequestRequest { Reason = reason },
            _serializerOptions,
            cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<AdminUserMediaRequestsDto> GetUserMediaRequestPolicyAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<AdminUserMediaRequestsDto>($"api/admin/media-requests/users/{userId}", _serializerOptions, cancellationToken)
            ?? new AdminUserMediaRequestsDto();

    public async Task UpdateUserMediaRequestPolicyAsync(Guid userId, UserMediaRequestPolicyDto policy, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync($"api/admin/media-requests/users/{userId}", policy, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MediaIssueDto>> GetMyMediaIssuesAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<MediaIssueDto>>("api/users/me/media-issues", _serializerOptions, cancellationToken) ?? [];

    public async Task<MediaIssueResult> CreateMediaIssueAsync(CreateMediaIssueRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/media-issues", request, _serializerOptions, cancellationToken);
        if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Forbidden)
            return new MediaIssueResult(null, await ReadProblemDetailAsync(response, cancellationToken));

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return new MediaIssueResult(
            await response.Content.ReadFromK7JsonAsync<MediaIssueDto>(_serializerOptions, cancellationToken), null);
    }

    public async Task CancelMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/media-issues/{issueId}", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MediaIssueDto>> GetAdminMediaIssuesAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<List<MediaIssueDto>>("api/admin/media-issues", _serializerOptions, cancellationToken) ?? [];

    public async Task ResolveMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            $"api/admin/media-issues/{issueId}/resolve", new CloseMediaIssueRequest { Note = note }, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task DismissMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync(
            $"api/admin/media-issues/{issueId}/dismiss", new CloseMediaIssueRequest { Note = note }, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task ReopenMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/admin/media-issues/{issueId}/reopen", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task DeleteMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"api/admin/media-issues/{issueId}", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<DiscoverySettingsDto> GetDiscoverySettingsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<DiscoverySettingsDto>("api/admin/discovery", _serializerOptions, cancellationToken)
            ?? new DiscoverySettingsDto();

    public async Task UpdateDiscoverySettingsAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/admin/discovery", settings, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<ArrConnectionResultDto> GetArrConnectionOptionsAsync(ArrConnectionRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/admin/discovery/arr-options", request, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromK7JsonAsync<ArrConnectionResultDto>(_serializerOptions, cancellationToken)
            ?? new ArrConnectionResultDto { Success = false };
    }

    public async Task<AdminRequestDestinationsDto> GetRequestDestinationsAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromK7JsonAsync<AdminRequestDestinationsDto>("api/admin/media-requests/destinations", _serializerOptions, cancellationToken)
            ?? new AdminRequestDestinationsDto();

    public async Task UpdateLibraryDestinationsAsync(
        LibraryMediaType mediaType, IReadOnlyList<LibraryDestinationDto> destinations, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            $"api/admin/media-requests/destinations/{mediaType}",
            new UpdateLibraryDestinationsRequest { Destinations = [.. destinations] },
            _serializerOptions,
            cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public Task<DiscoveryPreferencesDto> GetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        GetDiscoveryPreferencesAsync("api/discovery/preferences", cancellationToken);

    public Task UpdateDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        PutDiscoveryPreferencesAsync("api/discovery/preferences", preferences, cancellationToken);

    public Task ResetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        DeleteDiscoveryPreferencesAsync("api/discovery/preferences", cancellationToken);

    public async Task UpdateDiscoveryVisibilityAsync(DiscoveryVisibilityDto visibility, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync("api/discovery/visibility", visibility, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public Task ResetDiscoveryVisibilityAsync(CancellationToken cancellationToken = default) =>
        DeleteDiscoveryPreferencesAsync("api/discovery/visibility", cancellationToken);

    public Task<DiscoveryPreferencesDto> GetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        GetDiscoveryPreferencesAsync("api/admin/discovery/preferences", cancellationToken);

    public Task UpdateDefaultDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        PutDiscoveryPreferencesAsync("api/admin/discovery/preferences", preferences, cancellationToken);

    public Task ResetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default) =>
        DeleteDiscoveryPreferencesAsync("api/admin/discovery/preferences", cancellationToken);

    private async Task<DiscoveryPreferencesDto> GetDiscoveryPreferencesAsync(string path, CancellationToken cancellationToken) =>
        DiscoveryPreferencesRules.Normalize(
            await HttpClient.GetFromK7JsonAsync<DiscoveryPreferencesDto>(path, _serializerOptions, cancellationToken));

    private async Task PutDiscoveryPreferencesAsync(string path, DiscoveryPreferencesDto preferences, CancellationToken cancellationToken)
    {
        var response = await HttpClient.PutAsK7JsonAsync(path, preferences, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    private async Task DeleteDiscoveryPreferencesAsync(string path, CancellationToken cancellationToken)
    {
        var response = await HttpClient.DeleteAsync(path, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    private async Task<MediaRequestResult> ReadMediaRequestResultAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Forbidden)
        {
            var (code, diagnostic) = await ReadRefusalAsync(response, cancellationToken);
            return new MediaRequestResult(null, code, diagnostic);
        }

        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return new MediaRequestResult(
            await response.Content.ReadFromK7JsonAsync<MediaRequestDto>(_serializerOptions, cancellationToken), null);
    }

    private static string TitlePath(string prefix, MediaType mediaType, string externalId) =>
        $"{prefix}/{mediaType}/{Uri.EscapeDataString(externalId)}";

    // The server puts its error code in the detail of the problem it answers with.
    private static async Task<string?> ReadProblemDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await ReadRefusalAsync(response, cancellationToken)).Code;

    /// <summary>
    /// The code of a refusal (the detail of the problem the server answers with) and, when no
    /// code can be read, what the answer was: its status, its content type and encoding and the
    /// start of its body, for the diagnostic log of the client. A body that is not the problem of
    /// the server (a page put in its place on the way, a body cut short) is reported, not thrown.
    /// </summary>
    public static async Task<(string? Code, string? Diagnostic)> ReadRefusalAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string body;
        try
        {
            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
        {
            return (null, DescribeRefusal(response, "unreadable body: " + ex.GetType().Name));
        }

        if (ReadDetail(body) is { Length: > 0 } code)
            return (code, null);

        return (null, DescribeRefusal(response, body));
    }

    // The detail of a problem, whatever the case of its name.
    private static string? ReadDetail(string body)
    {
        try
        {
            using var problem = JsonDocument.Parse(body.TrimStart('\uFEFF'));
            if (problem.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var property in problem.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, "detail", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string DescribeRefusal(HttpResponseMessage response, string body)
    {
        const int MaxBody = 300;
        var headers = response.Content.Headers;
        var excerpt = body.Length > MaxBody ? body[..MaxBody] + "..." : body;
        return "status=" + (int)response.StatusCode
            + " type=" + (headers.ContentType?.ToString() ?? "none")
            + " encoding=" + (headers.ContentEncoding.Count > 0 ? string.Join(",", headers.ContentEncoding) : "none")
            + " length=" + body.Length
            + " body=" + excerpt.ReplaceLineEndings(" ");
    }
}
