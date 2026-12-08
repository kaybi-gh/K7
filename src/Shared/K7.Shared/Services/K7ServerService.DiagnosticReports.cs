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
        var response = await HttpClient.PostAsJsonAsync(
            "api/diagnostics/client-reports",
            payload,
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task<Guid> StoreDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default)
    {
        payload.Store = true;
        var response = await HttpClient.PostAsJsonAsync(
            "api/diagnostics/client-reports/receipt",
            payload,
            _serializerOptions,
            cancellationToken);
        response.EnsureSuccessStatusCode();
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
        return await HttpClient.GetByteArrayAsync("api/diagnostics/client-reports/" + id, cancellationToken);
    }

    public async Task DeleteDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync("api/diagnostics/client-reports/" + id, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<byte[]> DownloadServerDiagnosticReportAsync(CancellationToken cancellationToken = default)
    {
        return await HttpClient.GetByteArrayAsync("api/admin/reports/server", cancellationToken);
    }

    private sealed class RedactionKeyResponse
    {
        public string? Key { get; set; }
    }
}
