using System.Text;
using K7.Server.Web.Middleware;
using Microsoft.AspNetCore.Http;

namespace K7.Server.Web.SmokeTests;

[TestFixture]
public class EphemeralStreamTokenHlsMiddlewareTests
{
    [Test]
    public void AppendToken_ShouldCarryTokenIntoRelativeUris_WhenPlaylistHasMediaLinesAndUriAttributes()
    {
        var playlist = "#EXTM3U\r\n"
            + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio\",URI=\"audio/0/index.m3u8?streamSessionId=1\"\r\n"
            + "#EXT-X-STREAM-INF:BANDWIDTH=1000\r\n"
            + "video/1080p/index.m3u8\r\n";

        var result = EphemeralStreamTokenHlsMiddleware.AppendToken(playlist, "a+b");

        result.Should().Be("#EXTM3U\r\n"
            + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio\",URI=\"audio/0/index.m3u8?streamSessionId=1&ephemeral_token=a%2Bb\"\r\n"
            + "#EXT-X-STREAM-INF:BANDWIDTH=1000\r\n"
            + "video/1080p/index.m3u8?ephemeral_token=a%2Bb\r\n");
    }

    [Test]
    public void AppendToken_ShouldLeaveUriUnchanged_WhenUriIsAbsoluteOrAlreadyHasToken()
    {
        var playlist = "#EXT-X-MAP:URI=\"https://cdn.example/init.mp4\"\nsegments/0.m4s?ephemeral_token=x\n";

        EphemeralStreamTokenHlsMiddleware.AppendToken(playlist, "tok").Should().Be(playlist);
    }

    [Test]
    public async Task InvokeAsync_ShouldRewritePlaylistAndAllowAnyOrigin_WhenRequestCarriesToken()
    {
        var middleware = new EphemeralStreamTokenHlsMiddleware(async context =>
        {
            context.Response.ContentType = "application/vnd.apple.mpegurl";
            await context.Response.WriteAsync("#EXTM3U\nsegments/0.m4s\n");
        });
        var context = CreateContext("GET", "/api/indexed-files/1/hls-stream/video/1080p/index.m3u8", "?ephemeral_token=tok");

        await middleware.InvokeAsync(context);

        context.Response.Headers.AccessControlAllowOrigin.ToString().Should().Be("*");
        ReadBody(context).Should().Be("#EXTM3U\nsegments/0.m4s?ephemeral_token=tok\n");
    }

    [Test]
    public async Task InvokeAsync_ShouldAnswerPreflight_WhenRequestCarriesToken()
    {
        var called = false;
        var middleware = new EphemeralStreamTokenHlsMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("OPTIONS", "/api/indexed-files/1/hls-stream/manifest.m3u8", "?ephemeral_token=tok");
        context.Request.Headers.AccessControlRequestHeaders = "range";

        await middleware.InvokeAsync(context);

        called.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status204NoContent);
        context.Response.Headers.AccessControlAllowHeaders.ToString().Should().Be("range");
    }

    [Test]
    public async Task InvokeAsync_ShouldLeaveResponseAlone_WhenRequestHasNoToken()
    {
        var middleware = new EphemeralStreamTokenHlsMiddleware(async context =>
            await context.Response.WriteAsync("#EXTM3U\nsegments/0.m4s\n"));
        var context = CreateContext("GET", "/api/indexed-files/1/hls-stream/video/1080p/index.m3u8", string.Empty);

        await middleware.InvokeAsync(context);

        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").Should().BeFalse();
        ReadBody(context).Should().Be("#EXTM3U\nsegments/0.m4s\n");
    }

    private static DefaultHttpContext CreateContext(string method, string path, string query)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEnd();
    }
}
