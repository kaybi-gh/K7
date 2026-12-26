using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Requests;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace K7.Server.Infrastructure.ExternalServices.Federation;

public class PeerClient(
    HttpClient httpClient,
    IHttpClientFactory httpClientFactory,
    PeerAccessTokenCache tokenCache,
    IPeerUrlGuard peerUrlGuard,
    ILogger<PeerClient> logger) : IPeerClient
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task SendPeerRequestAsync(string remoteUrl, string localServerName, string localServerUrl, string token, CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(remoteUrl);
        var url = $"{remoteUrl.TrimEnd('/')}/api/federation/peer-request";
        var payload = new { RequesterUrl = localServerUrl, RequesterName = localServerName, Token = token };
        await PostHandshakeAsync(url, payload, cancellationToken);
    }

    public async Task SendPeerConfirmAsync(string remoteUrl, string token, string clientId, string clientSecret, string? federationAssertionSecret = null, CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(remoteUrl);
        var url = $"{remoteUrl.TrimEnd('/')}/api/federation/peer-confirm";
        var payload = new { Token = token, ClientId = clientId, ClientSecret = clientSecret, FederationAssertionSecret = federationAssertionSecret };
        await PostHandshakeAsync(url, payload, cancellationToken);
    }

    public async Task SendPeerRejectAsync(string requesterUrl, string providerUrl, string peeringToken, CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(requesterUrl);
        var url = $"{requesterUrl.TrimEnd('/')}/api/federation/peer-reject";
        var payload = new PeerRejectRequest(providerUrl, peeringToken);
        await PostHandshakeAsync(url, payload, cancellationToken);
    }

    public async Task<string?> GetAccessTokenAsync(string baseUrl, string clientId, string clientSecret, CancellationToken cancellationToken = default)
    {
        try
        {
            peerUrlGuard.EnsureAllowedOutgoingUrl(baseUrl);
        }
        catch (InvalidOperationException ex)
        {
            // Unresolvable / disallowed peer URL must not fail the whole request for
            // multi-peer consumers (social discovery, federated reviews, etc.).
            logger.LogWarning(ex, "Skipping peer token request for disallowed or unresolvable URL {BaseUrl}", baseUrl);
            return null;
        }

        if (tokenCache.TryGet(baseUrl, clientId, out var cached) && cached is not null)
            return cached;

        try
        {
            return await tokenCache.WithLockAsync(baseUrl, clientId, async ct =>
            {
                // Another waiter may have filled the cache while we queued.
                if (tokenCache.TryGet(baseUrl, clientId, out var raced) && raced is not null)
                    return raced;

                var url = $"{baseUrl.TrimEnd('/')}/connect/token";
                var content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = clientId,
                    ["client_secret"] = clientSecret,
                    ["scope"] = "peer"
                });

                var response = await httpClient.PostAsync(url, content, ct);
                if (!response.IsSuccessStatusCode)
                {
                    var errorBody = await response.Content.ReadAsStringAsync(ct);
                    logger.LogWarning("Token request to {Url} failed with {StatusCode}: {ErrorBody}", url, (int)response.StatusCode, errorBody);
                    return null;
                }

                var result = await response.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions, ct);
                if (string.IsNullOrEmpty(result?.AccessToken))
                    return null;

                tokenCache.Set(baseUrl, clientId, result.AccessToken, result.ExpiresIn ?? 3600);
                return result.AccessToken;
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Peer token request to {BaseUrl} failed; treating peer as unreachable", baseUrl);
            return null;
        }
    }

    public async Task<IReadOnlyList<PeerLibraryDto>> GetRemoteLibrariesAsync(string baseUrl, string accessToken, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/libraries";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<PeerLibraryDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<PeerMediaDto>> GetRemoteMediaAsync(string baseUrl, string accessToken, Guid libraryId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/libraries/{libraryId}/media";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<PeerMediaDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<StreamingSessionDto?> CreateRemoteStreamSessionAsync(string baseUrl, string accessToken, CreateFederationStreamSessionRequest request, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/stream-sessions";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url);
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        httpRequest.Content = JsonContent.Create(request, options: _jsonOptions);

        var response = await httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Failed to create remote stream session on {BaseUrl}: {StatusCode}", baseUrl, (int)response.StatusCode);
            if (response.StatusCode == HttpStatusCode.UnsupportedMediaType)
                throw new VideoTranscodingDisabledException();

            return null;
        }

        return await response.Content.ReadFromJsonAsync<StreamingSessionDto>(_jsonOptions, cancellationToken);
    }

    public async Task<HttpResponseMessage> ProxyStreamContentAsync(
        string baseUrl,
        string accessToken,
        Guid sessionId,
        string path,
        CancellationToken cancellationToken = default,
        string? rangeHeader = null)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(baseUrl);
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/stream-sessions/{sessionId}/{path}";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, url);
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (!string.IsNullOrEmpty(rangeHeader))
            httpRequest.Headers.TryAddWithoutValidation("Range", rangeHeader);

        var streamClient = httpClientFactory.CreateClient(
            K7.Server.Infrastructure.ExternalServices.DependencyInjection.PeerStreamHttpClient);
        return await streamClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public async Task<IReadOnlyList<HlsSegmentDto>> GetRemoteHlsSegmentsAsync(
        string baseUrl,
        string accessToken,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(baseUrl);
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/stream-sessions/{sessionId}/hls-segments";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "GetRemoteHlsSegmentsAsync failed with {StatusCode} for session {SessionId}",
                (int)response.StatusCode,
                sessionId);
            return [];
        }

        return await response.Content.ReadFromJsonAsync<List<HlsSegmentDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<PeerFullMediaMetadataDto?> GetRemoteMediaMetadataAsync(string baseUrl, string accessToken, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/media/{mediaId}/metadata";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("GetRemoteMediaMetadataAsync failed with {StatusCode} for media {MediaId}", (int)response.StatusCode, mediaId);
            return null;
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is null || !contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("GetRemoteMediaMetadataAsync received non-JSON response ({ContentType}) for media {MediaId}", contentType, mediaId);
            return null;
        }

        return await response.Content.ReadFromJsonAsync<PeerFullMediaMetadataDto>(_jsonOptions, cancellationToken);
    }

    public async Task<IndexedFileDto?> GetRemoteFileDetailsAsync(string baseUrl, string accessToken, Guid fileId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/indexed-files/{fileId}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<IndexedFileDto>(_jsonOptions, cancellationToken);
    }

    public async Task<HttpResponseMessage> GetRemoteMetadataPictureAsync(
        string baseUrl,
        string accessToken,
        Guid pictureId,
        MetadataPictureSize? size = null,
        CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(baseUrl);
        var url = $"{baseUrl.TrimEnd('/')}/api/metadata-pictures/{pictureId}";
        if (size is not null)
            url += $"?size={size}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public async Task NotifyMediaAsync(string baseUrl, string accessToken, Guid libraryId, Guid mediaId, PeerMediaNotificationType type, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/media-notify";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new { LibraryId = libraryId, MediaId = mediaId, Type = type });

        var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task NotifyRevocationAsync(string baseUrl, string accessToken, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/revoke-notify";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task NotifyProviderRevocationAsync(
        string requesterUrl,
        string providerUrl,
        string assertionSecret,
        CancellationToken cancellationToken = default)
    {
        peerUrlGuard.EnsureAllowedOutgoingUrl(requesterUrl);
        var url = $"{requesterUrl.TrimEnd('/')}/api/federation/provider-revoke-notify";
        var payload = FederationCallbackProof.CreateProviderRevoke(providerUrl, assertionSecret);
        await PostHandshakeAsync(url, payload, cancellationToken);
    }

    public async Task NotifyShareUpdateAsync(string baseUrl, string accessToken, IReadOnlyList<Guid> sharedLibraryIds, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/share-update-notify";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new { SharedLibraryIds = sharedLibraryIds });

        var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> PingAsync(string baseUrl, string accessToken, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/ping";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await httpClient.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> IsReachableAsync(string baseUrl, CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"{baseUrl.TrimEnd('/')}/.well-known/openid-configuration";
            var response = await httpClient.GetAsync(url, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<FederatedUserRef>> GetRemoteSocialUsersAsync(
        string baseUrl, string accessToken, string viewerAssertion, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedUserRef>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedReviewDto>> GetRemoteSocialReviewsAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/reviews";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedReviewDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedCollectionDto>> GetRemoteSocialCollectionsAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/collections";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedCollectionDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedPlaylistDto>> GetRemoteSocialPlaylistsAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/playlists";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedPlaylistDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedDynamicPlaylistDto>> GetRemoteSocialDynamicPlaylistsAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/dynamic-playlists";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedDynamicPlaylistDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederationPlaybackEntryDto>> GetRemotePlaybackHistoryAsync(
        string baseUrl, string accessToken, string viewerAssertion, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/playback-history";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederationPlaybackEntryDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FederatedUserPlaybackEntryDto>> GetRemoteSocialPlaybackHistoryAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/playback-history";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return [];

        return await response.Content.ReadFromJsonAsync<List<FederatedUserPlaybackEntryDto>>(_jsonOptions, cancellationToken) ?? [];
    }

    public async Task<TasteProfileDto?> GetRemoteSocialTasteProfileAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/taste-profile";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<TasteProfileDto>(_jsonOptions, cancellationToken);
    }

    public async Task<RetrospectiveDto?> GetRemoteSocialRetrospectiveAsync(
        string baseUrl, string accessToken, string viewerAssertion, Guid originUserId, CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/federation/social/users/{originUserId}/retrospective";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-K7-Federation-Viewer", viewerAssertion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<RetrospectiveDto>(_jsonOptions, cancellationToken);
    }

    private async Task PostHandshakeAsync(string url, object payload, CancellationToken cancellationToken)
    {
        try
        {
            var response = await httpClient.PostAsJsonAsync(url, payload, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new PeerServerUnavailableException("The remote peer is unreachable.");
        }
        catch (PeerServerUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogWarning(ex, "Peer handshake request to {Url} failed", url);
            throw new PeerServerUnavailableException("The remote peer is unreachable.");
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn);
}
