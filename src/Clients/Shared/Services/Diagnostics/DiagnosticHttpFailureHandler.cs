using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services.Diagnostics;

public sealed class DiagnosticHttpFailureHandler(IClientDiagnosticLog log) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var path = request.RequestUri?.AbsolutePath ?? request.RequestUri?.ToString() ?? "";
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            if ((int)response.StatusCode >= 400)
            {
                log.Write(
                    LogLevel.Warning,
                    "K7.Http",
                    request.Method.Method + " " + path + " status=" + (int)response.StatusCode + " ms=" + Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("0"),
                    null);
            }

            return response;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Write(
                LogLevel.Warning,
                "K7.Http",
                request.Method.Method + " " + path + " failed ms=" + Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("0"),
                ex);
            throw;
        }
    }
}
