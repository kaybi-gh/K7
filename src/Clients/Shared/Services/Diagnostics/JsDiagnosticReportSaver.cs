using Microsoft.JSInterop;

namespace K7.Clients.Shared.Services.Diagnostics;

public sealed class JsDiagnosticReportSaver(IJSRuntime js) : IDiagnosticReportSaver
{
    public Task SaveAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default) =>
        js.InvokeVoidAsync("K7.downloadBytes", cancellationToken, fileName, Convert.ToBase64String(bytes), "application/zip").AsTask();
}
