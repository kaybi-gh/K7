namespace K7.Shared;

/// <summary>
/// Bound on how long an API call waits for the server's response headers. The HttpClient
/// default (100 s) left a dead network hanging every screen and the radio refill for minutes.
/// Uploads and calls flagged with <see cref="AllowingSlowResponse"/> keep the HttpClient bound.
/// </summary>
public static class ApiRequestTimeout
{
    public static readonly TimeSpan ResponseWait = TimeSpan.FromSeconds(15);

    private static readonly HttpRequestOptionsKey<bool> AllowSlowResponseKey = new("K7.AllowSlowResponse");

    /// <summary>
    /// For calls the server may legitimately take longer to answer (report builds).
    /// </summary>
    public static HttpRequestMessage AllowingSlowResponse(this HttpRequestMessage request)
    {
        request.Options.Set(AllowSlowResponseKey, true);
        return request;
    }

    public static bool AppliesTo(HttpRequestMessage request)
    {
        if (request.Options.TryGetValue(AllowSlowResponseKey, out var allowSlow) && allowSlow)
            return false;

        // The wait covers the request body too: a file upload on a slow uplink is not a dead server.
        return request.Content is not (MultipartContent or StreamContent);
    }
}
