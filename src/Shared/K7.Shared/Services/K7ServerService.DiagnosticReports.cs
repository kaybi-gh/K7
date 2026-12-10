using System.Net.Http.Json;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    public async Task<string?> GetDiagnosticRedactionKeyAsync(CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.GetFromJsonAsync<RedactionKeyResponse>(
            "api/diagnostics/redaction-key",
            _serializerOptions,
            cancellationToken);
        return response?.Key;
    }

    public async Task<byte[]> SubmitDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default)
    {
        using var response = await SendSlowAsync(
            HttpMethod.Post,
            "api/diagnostics/client-reports",
            JsonContent.Create(payload, options: _serializerOptions),
            cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task<Guid> StoreDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default)
    {
        payload.Store = true;
        using var response = await SendSlowAsync(
            HttpMethod.Post,
            "api/diagnostics/client-reports/receipt",
            JsonContent.Create(payload, options: _serializerOptions),
            cancellationToken);
        var receipt = await response.Content.ReadFromJsonAsync<ClientDiagnosticReportReceiptDto>(_serializerOptions, cancellationToken);
        return receipt?.Id ?? Guid.Empty;
    }

    public async Task<IReadOnlyList<ClientDiagnosticReportListItemDto>> ListDiagnosticReportsAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetFromJsonAsync<List<ClientDiagnosticReportListItemDto>>(
            "api/diagnostics/client-reports",
            _serializerOptions,
            cancellationToken) ?? [];
    }

    public async Task<byte[]> DownloadDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await SendSlowAsync(HttpMethod.Get, "api/diagnostics/client-reports/" + id, null, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task DeleteDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/diagnostics/client-reports/" + id, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<byte[]> DownloadServerDiagnosticReportAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendSlowAsync(HttpMethod.Get, "api/admin/reports/server", null, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <summary>
    /// Report calls build or freeze a whole report on the server: exempt from the short API response bound.
    /// </summary>
    private async Task<HttpResponseMessage> SendSlowAsync(
        HttpMethod method,
        string uri,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        request.AllowingSlowResponse();
        var response = await HttpClient.SendAsync(request, cancellationToken);
        try
        {
            response.EnsureSuccessStatusCode();
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private sealed class RedactionKeyResponse
    {
        public string? Key { get; set; }
    }
}
