using K7.Server.Application.Common.Models;

namespace K7.Server.Web.Infrastructure;

public static class HttpContentResultMapper
{
    public static IResult ToIResult(this HttpContentResult result) => result switch
    {
        FileHttpContentResult file => file.LongRunning
            ? MediaStreamHttp.File(file.FilePath, file.ContentType, file.FileDownloadName)
            : Results.File(
                file.FilePath,
                contentType: file.ContentType,
                enableRangeProcessing: file.EnableRangeProcessing,
                fileDownloadName: file.FileDownloadName),
        StreamHttpContentResult stream => Results.File(
            stream.OpenStream(),
            contentType: stream.ContentType,
            fileDownloadName: stream.FileDownloadName),
        BytesHttpContentResult bytes => WithHeaders(
            Results.Bytes(bytes.Content, contentType: bytes.ContentType),
            bytes.Headers),
        TextHttpContentResult text => WithHeaders(
            Results.Text(text.Content, text.ContentType, statusCode: text.StatusCode),
            text.Headers),
        EmptyHttpContentResult empty => Results.StatusCode(empty.StatusCode),
        JsonHttpContentResult json => Results.Json(json.Body, statusCode: json.StatusCode),
        CreatedHttpContentResult created => Results.Created(created.Location, created.Body),
        ConflictHttpContentResult conflict => Results.Conflict(conflict.Body),
        RedirectHttpContentResult redirect => redirect.Permanent
            ? Results.Redirect(redirect.Location, permanent: true)
            : Results.Redirect(redirect.Location),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, "Unsupported HTTP content result type.")
    };

    private static IResult WithHeaders(IResult inner, IReadOnlyDictionary<string, string>? headers) =>
        headers is { Count: > 0 } ? new HeaderedHttpResult(inner, headers) : inner;

    private sealed class HeaderedHttpResult(IResult inner, IReadOnlyDictionary<string, string> headers) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            foreach (var pair in headers)
                httpContext.Response.Headers[pair.Key] = pair.Value;

            await inner.ExecuteAsync(httpContext);
        }
    }
}
