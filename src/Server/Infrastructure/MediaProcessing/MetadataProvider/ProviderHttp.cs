using System.Reflection;
using System.Text.Json;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>What the calls to the services outside the server have in common.</summary>
internal static class ProviderHttp
{
    private static readonly string _userAgent =
        $"K7/{Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0"}";

    /// <summary>Says who is calling, and that JSON is expected.</summary>
    public static void Identify(HttpClient client)
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd(_userAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>A picture is never asked without TLS.</summary>
    public static string ToHttps(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? $"https://{url[7..]}" : url;

    /// <summary>The service failed or did not answer, as opposed to the caller giving up.</summary>
    public static bool IsFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>
    /// Runs a call with the time limit of <paramref name="client"/> over the whole of it. The
    /// limit of an <see cref="HttpClient"/> stops at the headers when the body is read as it
    /// comes: a service that sends its headers and then stalls would hold the caller for ever.
    /// Running out of time, or losing the connection half way, is reported as a failed call.
    /// </summary>
    public static async Task<T> WithDeadlineAsync<T>(
        HttpClient client, Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (client.Timeout > TimeSpan.Zero && client.Timeout != Timeout.InfiniteTimeSpan)
            deadline.CancelAfter(client.Timeout);

        try
        {
            return await read(deadline.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The service did not answer in time.", ex);
        }
        catch (IOException ex)
        {
            throw new HttpRequestException("The answer of the service was cut short.", ex);
        }
    }
}
