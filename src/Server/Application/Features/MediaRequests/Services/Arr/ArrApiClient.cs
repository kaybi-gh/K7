using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <param name="ApiVersion">Radarr and Sonarr speak <c>v3</c>, Lidarr <c>v1</c>.</param>
public sealed record ArrConnection(string BaseUrl, string ApiKey, string ApiVersion = ArrConnection.DefaultApiVersion)
{
    public const string DefaultApiVersion = "v3";
    public const string LidarrApiVersion = "v1";

    /// <summary>The version of the API a kind of service speaks.</summary>
    public static string ApiVersionOf(string? kind) => kind == MediaServiceKinds.Lidarr ? LidarrApiVersion : DefaultApiVersion;

    public bool IsComplete => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// The part of the Radarr, Sonarr and Lidarr HTTP API that they share. Answers are read as JSON
/// nodes: a title found by lookup is sent back as it came, with a few fields set, so fields
/// K7 does not know stay untouched.
/// </summary>
public class ArrApiClient(IHttpClientFactory httpClientFactory)
{
    private const string ApiKeyHeader = "X-Api-Key";
    private const int MaxErrorLength = 240;

    /// <summary>Null when the service answers 404.</summary>
    public virtual async Task<JsonNode?> GetAsync(ArrConnection connection, string path, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, connection, path);
        using var response = await CreateClient().SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync(response, cancellationToken);
    }

    public virtual async Task<JsonNode?> PostAsync(ArrConnection connection, string path, JsonNode body, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Post, connection, path);
        request.Content = JsonContent.Create(body);
        using var response = await CreateClient().SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync(response, cancellationToken);
    }

    public virtual async Task<JsonNode?> PutAsync(ArrConnection connection, string path, JsonNode body, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Put, connection, path);
        request.Content = JsonContent.Create(body);
        using var response = await CreateClient().SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync(response, cancellationToken);
    }

    /// <summary>
    /// Reads what an instance offers with an address and a key that may not be saved yet.
    /// The metadata profiles are read from a Lidarr only: the others have none. A
    /// failure is returned, not thrown: the administrator is testing the connection.
    /// </summary>
    public virtual async Task<ArrConnectionResultDto> ReadOptionsAsync(ArrConnection connection, CancellationToken cancellationToken = default)
    {
        if (!connection.IsComplete || !Uri.TryCreate(connection.BaseUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new ArrConnectionResultDto { Success = false, Error = "An http(s) address and an API key are required." };

        try
        {
            var status = await GetAsync(connection, "system/status", cancellationToken);
            var profiles = await GetAsync(connection, "qualityprofile", cancellationToken);
            var folders = await GetAsync(connection, "rootfolder", cancellationToken);
            var metadataProfiles = connection.ApiVersion == ArrConnection.LidarrApiVersion
                ? await GetAsync(connection, "metadataprofile", cancellationToken)
                : null;

            return new ArrConnectionResultDto
            {
                Success = true,
                Version = status?["version"]?.GetValue<string>(),
                QualityProfiles = ReadProfiles(profiles),
                MetadataProfiles = ReadProfiles(metadataProfiles),
                RootFolders = (folders as JsonArray ?? [])
                    .Select(f => f?["path"]?.GetValue<string>())
                    .Where(p => !string.IsNullOrEmpty(p))
                    .Select(p => p!)
                    .ToList()
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            if (cancellationToken.IsCancellationRequested)
                throw;

            return new ArrConnectionResultDto { Success = false, Error = ex.Message };
        }
    }

    private static List<ArrQualityProfileDto> ReadProfiles(JsonNode? profiles) =>
        (profiles as JsonArray ?? [])
            .Where(p => p?["id"] is not null)
            .Select(p => new ArrQualityProfileDto
            {
                Id = p!["id"]!.GetValue<int>(),
                Name = p["name"]?.GetValue<string>() ?? string.Empty
            })
            .ToList();

    private HttpClient CreateClient() =>
        httpClientFactory.CreateClient(DependencyInjection.MediaRequestHttpClient);

    private static HttpRequestMessage CreateRequest(HttpMethod method, ArrConnection connection, string path)
    {
        var request = new HttpRequestMessage(method, $"{connection.BaseUrl.TrimEnd('/')}/api/{connection.ApiVersion}/{path}");
        request.Headers.Add(ApiKeyHeader, connection.ApiKey);
        return request;
    }

    private static async Task<JsonNode?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var detail = await response.Content.ReadAsStringAsync(cancellationToken);
        if (detail.Length > MaxErrorLength)
            detail = detail[..MaxErrorLength] + "...";

        throw new HttpRequestException(
            $"HTTP {(int)response.StatusCode}: {(string.IsNullOrWhiteSpace(detail) ? response.ReasonPhrase : detail)}",
            inner: null,
            response.StatusCode);
    }
}
