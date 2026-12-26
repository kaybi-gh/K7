using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Federation.Queries.GetRemoteStreamContent;

public record GetRemoteStreamContentQuery(
    Guid SessionId,
    string Path,
    string QueryString,
    string? RangeHeader = null) : IRequest<RemoteStreamProxyResult>;

public record RemoteStreamProxyResult(
    int StatusCode,
    Stream? Body,
    string? ContentType,
    long? ContentLength,
    IReadOnlyDictionary<string, string[]> ForwardHeaders);

public class GetRemoteStreamContentQueryHandler(
    IApplicationDbContext context,
    IPeerAuthorizationService peerAuthorization,
    IPeerClient peerClient,
    IVideoTranscodingPolicy transcodingPolicy)
    : IRequestHandler<GetRemoteStreamContentQuery, RemoteStreamProxyResult>
{
    public async Task<RemoteStreamProxyResult> Handle(
        GetRemoteStreamContentQuery request,
        CancellationToken cancellationToken)
    {
        var session = await context.StreamSessions
            .Include(s => s.PeerServer)
            .FirstOrDefaultAsync(s => s.Id == request.SessionId && s.RemoteSessionId != null, cancellationToken);

        if (session?.PeerServer is null || session.RemoteSessionId is null)
            throw new NotFoundException(request.SessionId.ToString(), "StreamSession");

        if (session.PeerServer.Status != PeerStatus.Active)
            throw new PeerServerUnavailableException("Peer server is not active");

        if (AsksForVideoEncode(request.Path, request.QueryString)
            && !await transcodingPolicy.IsAllowedForCurrentUserAsync(cancellationToken))
        {
            throw new VideoTranscodingDisabledException();
        }

        var auth = await peerAuthorization.AuthenticateOutboundAsync(session.PeerServerId!.Value, cancellationToken);
        if (auth is null)
            throw new HttpRequestException("Failed to authenticate with peer.");

        var (peer, token) = auth.Value;
        var fullPath = $"{request.Path}{request.QueryString}";

        // Peer execution only proxies direct-stream (with Range). HLS is served locally.
        var rangeHeader = request.Path.Equals("direct-stream", StringComparison.OrdinalIgnoreCase)
            ? request.RangeHeader
            : null;

        var response = await peerClient.ProxyStreamContentAsync(
            peer.BaseUrl,
            token,
            session.RemoteSessionId.Value,
            fullPath,
            cancellationToken,
            rangeHeader);

        var forwardHeaders = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers)
        {
            if (header.Key.Equals("Accept-Ranges", StringComparison.OrdinalIgnoreCase)
                || header.Key.Equals("Content-Range", StringComparison.OrdinalIgnoreCase))
            {
                forwardHeaders[header.Key] = header.Value.ToArray();
            }
        }

        foreach (var header in response.Content.Headers)
        {
            if (header.Key.Equals("Content-Range", StringComparison.OrdinalIgnoreCase)
                || header.Key.Equals("Accept-Ranges", StringComparison.OrdinalIgnoreCase))
            {
                forwardHeaders[header.Key] = header.Value.ToArray();
            }
        }

        Stream? body = null;
        // 206 Partial Content is success for Range requests.
        if (response.IsSuccessStatusCode || (int)response.StatusCode == 206)
            body = await response.Content.ReadAsStreamAsync(cancellationToken);

        return new RemoteStreamProxyResult(
            (int)response.StatusCode,
            body,
            response.Content.Headers.ContentType?.ToString(),
            response.Content.Headers.ContentLength,
            forwardHeaders);
    }

    /// <summary>True for a video playlist or segment that the source server would re-encode.</summary>
    internal static bool AsksForVideoEncode(string path, string queryString)
    {
        const string videoPrefix = "hls-stream/video/";
        if (!path.StartsWith(videoPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        return !path.StartsWith(videoPrefix + "original/", StringComparison.OrdinalIgnoreCase)
            || queryString.Contains("TranscodingVideoCodec=", StringComparison.OrdinalIgnoreCase)
            || queryString.Contains("SubtitleBurnInStreamIndex=", StringComparison.OrdinalIgnoreCase);
    }
}
