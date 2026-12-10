using K7.Shared;

namespace K7.Clients.Shared.Services;

/// <summary>
/// Fails an API call that gets no response headers within <see cref="ApiRequestTimeout.ResponseWait"/>.
/// Innermost handler, so each attempt (including the retry after a token refresh) gets its own bound.
/// Throws what an HttpClient timeout throws, so existing catch blocks behave the same, only sooner.
/// </summary>
public sealed class ApiResponseTimeoutHandler(TimeSpan responseWait) : DelegatingHandler
{
    public ApiResponseTimeoutHandler()
        : this(ApiRequestTimeout.ResponseWait)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!ApiRequestTimeout.AppliesTo(request))
            return await base.SendAsync(request, cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(responseWait);
        try
        {
            return await base.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException ex) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            var message = "No response from the server within " + responseWait.TotalSeconds + " s.";
            throw new TaskCanceledException(message, new TimeoutException(message, ex));
        }
    }
}
