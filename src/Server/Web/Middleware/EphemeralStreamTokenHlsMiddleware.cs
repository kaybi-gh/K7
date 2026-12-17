using System.Text;
using K7.Server.Web.Infrastructure;

namespace K7.Server.Web.Middleware;

/// <summary>
/// Lets a Cast receiver play a stream that carries an ephemeral token. The receiver sends no
/// cookie or header, and its player requests the stream from another origin: the token is
/// carried into every URI of an HLS playlist, and requests that carry it may come from any origin.
/// The token is the only credential, so no other request is affected.
/// </summary>
public sealed class EphemeralStreamTokenHlsMiddleware(RequestDelegate next)
{
    private const string ExposedHeaders = "Content-Length, Content-Range, Accept-Ranges";

    public async Task InvokeAsync(HttpContext context)
    {
        var token = context.Request.Query[EphemeralStreamTokenDefaults.QueryParameterName].FirstOrDefault();
        if (string.IsNullOrEmpty(token) || !context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var headers = context.Response.Headers;
        headers.AccessControlAllowOrigin = "*";
        headers.AccessControlExposeHeaders = ExposedHeaders;

        if (HttpMethods.IsOptions(context.Request.Method))
        {
            headers.AccessControlAllowMethods = "GET, HEAD, OPTIONS";
            var requestedHeaders = context.Request.Headers.AccessControlRequestHeaders.ToString();
            if (!string.IsNullOrEmpty(requestedHeaders))
                headers.AccessControlAllowHeaders = requestedHeaders;
            headers.AccessControlMaxAge = "600";
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        if (!IsPlaylist(context.Request.Path))
        {
            await next(context);
            return;
        }

        var cancellationToken = context.RequestAborted;
        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = original;
        }

        buffer.Position = 0;
        if (context.Response.StatusCode != StatusCodes.Status200OK || buffer.Length == 0)
        {
            await buffer.CopyToAsync(original, cancellationToken);
            return;
        }

        string playlist;
        using (var reader = new StreamReader(buffer, Encoding.UTF8, leaveOpen: true))
            playlist = await reader.ReadToEndAsync(cancellationToken);

        var bytes = Encoding.UTF8.GetBytes(AppendToken(playlist, token));
        context.Response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes, cancellationToken);
    }

    internal static bool IsPlaylist(PathString path) =>
        path.Value?.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Adds the token to every relative URI of the playlist: media lines and URI attributes.</summary>
    internal static string AppendToken(string playlist, string token)
    {
        var builder = new StringBuilder(playlist.Length + 256);
        var lines = playlist.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
                builder.Append('\n');

            var line = lines[i];
            var trimmed = line.TrimEnd('\r');
            var lineEnd = line[trimmed.Length..];

            if (trimmed.Length == 0)
                builder.Append(line);
            else if (trimmed.StartsWith('#'))
                builder.Append(AppendTokenToUriAttribute(trimmed, token)).Append(lineEnd);
            else
                builder.Append(AppendTokenToUri(trimmed, token)).Append(lineEnd);
        }

        return builder.ToString();
    }

    private static string AppendTokenToUriAttribute(string tagLine, string token)
    {
        const string attribute = "URI=\"";
        var start = tagLine.IndexOf(attribute, StringComparison.Ordinal);
        if (start < 0)
            return tagLine;

        var valueStart = start + attribute.Length;
        var valueEnd = tagLine.IndexOf('"', valueStart);
        if (valueEnd < 0)
            return tagLine;

        var uri = tagLine[valueStart..valueEnd];
        return string.Concat(tagLine.AsSpan(0, valueStart), AppendTokenToUri(uri, token), tagLine.AsSpan(valueEnd));
    }

    private static string AppendTokenToUri(string uri, string token)
    {
        // An absolute URI may point at another host: it must not receive the token.
        if (uri.Length == 0 || uri.Contains("://", StringComparison.Ordinal) || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return uri;
        if (uri.Contains(EphemeralStreamTokenDefaults.QueryParameterName + "=", StringComparison.Ordinal))
            return uri;

        var fragmentIndex = uri.IndexOf('#');
        var fragment = fragmentIndex >= 0 ? uri[fragmentIndex..] : string.Empty;
        var withoutFragment = fragmentIndex >= 0 ? uri[..fragmentIndex] : uri;
        var separator = withoutFragment.Contains('?') ? "&" : "?";
        return $"{withoutFragment}{separator}{EphemeralStreamTokenDefaults.QueryParameterName}={Uri.EscapeDataString(token)}{fragment}";
    }
}
