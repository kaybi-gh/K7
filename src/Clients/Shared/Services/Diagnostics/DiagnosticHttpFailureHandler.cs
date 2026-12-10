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
        // A cancellation the caller did not ask for is a timeout: log it, it is the dead-network case.
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var outcome = ex is OperationCanceledException ? " timed out ms=" : " failed ms=";
            log.Write(
                LogLevel.Warning,
                "K7.Http",
                request.Method.Method + " " + path + outcome + Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("0"),
                ex);
            throw;
        }
    }
}
