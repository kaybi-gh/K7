using System.Net;
using System.Net.Http.Json;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;
using K7.Shared.Json;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    public async Task<RetrospectiveAvailabilityDto> GetRetrospectiveAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<RetrospectiveAvailabilityDto>(
            "api/retrospectives/availability", _serializerOptions, cancellationToken);
        return result ?? new RetrospectiveAvailabilityDto();
    }

    public async Task<RetrospectiveDto?> GetMyRetrospectiveAsync(int year, string? timeZoneId = null, CancellationToken cancellationToken = default)
    {
        var url = $"api/retrospectives/me?year={year}";
        if (!string.IsNullOrWhiteSpace(timeZoneId))
            url += $"&timeZone={Uri.EscapeDataString(timeZoneId)}";

        var response = await HttpClient.GetAsync(url, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromK7JsonAsync<RetrospectiveDto>(_serializerOptions, cancellationToken);
    }

    public async Task SetMyTimeZoneAsync(string timeZoneId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsK7JsonAsync(
            "api/users/me/time-zone", new UpdateTimeZoneRequest(timeZoneId), _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<RetrospectiveLinkDto>> GetRetrospectiveLinksAsync(bool all = false, CancellationToken cancellationToken = default)
    {
        var result = await HttpClient.GetFromK7JsonAsync<List<RetrospectiveLinkDto>>(
            $"api/retrospectives/links?all={(all ? "true" : "false")}", _serializerOptions, cancellationToken);
        return result ?? [];
    }

    public Task<PaginatedListDto<RetrospectiveLinkDto>> GetRetrospectiveLinksPageAsync(
        RetrospectiveLinksPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<RetrospectiveLinkDto>("api/retrospectives/links", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["all"] = "true",
            ["id"] = request.Id?.ToString(),
            ["userId"] = request.UserId?.ToString(),
            ["status"] = request.Status?.ToString(),
            ["search"] = request.Search,
            ["sort"] = request.Sort.ToString()
        }, cancellationToken);

    public async Task<RetrospectiveLinkCreatedDto> CreateRetrospectiveLinkAsync(CreateRetrospectiveLinkRequest request, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsK7JsonAsync("api/retrospectives/links", request, _serializerOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<RetrospectiveLinkCreatedDto>(_serializerOptions, cancellationToken))!;
    }

    public async Task RevokeRetrospectiveLinkAsync(Guid linkId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/retrospectives/links/{linkId}/revoke", content: null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<RetrospectiveLinkCreatedDto> RegenerateRetrospectiveLinkAsync(Guid linkId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/retrospectives/links/{linkId}/regenerate", content: null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromK7JsonAsync<RetrospectiveLinkCreatedDto>(_serializerOptions, cancellationToken))!;
    }
}
