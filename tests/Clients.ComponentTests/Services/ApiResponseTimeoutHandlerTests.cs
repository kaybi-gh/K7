using System.Net;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Shared;
using Microsoft.Extensions.Logging;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class ApiResponseTimeoutHandlerTests
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(100);

    [Test]
    public async Task SendAsync_ShouldThrowATimeout_WhenTheServerDoesNotAnswerInTime()
    {
        using var client = ClientOver(new ApiResponseTimeoutHandler(ShortWait), new SilentServer());

        var act = () => client.GetAsync("api/users/me");

        var thrown = await act.Should().ThrowAsync<TaskCanceledException>();
        thrown.Which.InnerException.Should().BeOfType<TimeoutException>();
    }

    [Test]
    public async Task SendAsync_ShouldWaitForTheServer_WhenTheCallAllowsASlowResponse()
    {
        using var client = ClientOver(new ApiResponseTimeoutHandler(ShortWait), new SlowServer(TimeSpan.FromMilliseconds(300)));
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/admin/reports/server").AllowingSlowResponse();

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task SendAsync_ShouldWaitForTheServer_WhenTheCallUploadsAFile()
    {
        using var client = ClientOver(new ApiResponseTimeoutHandler(ShortWait), new SlowServer(TimeSpan.FromMilliseconds(300)));
        using var content = new MultipartFormDataContent { { new StreamContent(new MemoryStream([1, 2, 3])), "file", "a.jpg" } };

        using var response = await client.PostAsync("api/users/me/avatar", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task SendAsync_ShouldKeepTheCallerCancellation_WhenTheCallerGivesUp()
    {
        using var client = ClientOver(new ApiResponseTimeoutHandler(TimeSpan.FromSeconds(30)), new SilentServer());
        using var cts = new CancellationTokenSource(ShortWait);

        var act = () => client.GetAsync("api/users/me", cts.Token);

        var thrown = await act.Should().ThrowAsync<TaskCanceledException>();
        (thrown.Which.InnerException is TimeoutException).Should().BeFalse();
    }

    [Test]
    public async Task DiagnosticHandler_ShouldLogTheTimeout_WhenTheServerDoesNotAnswerInTime()
    {
        var log = Substitute.For<IClientDiagnosticLog>();
        var diagnostics = new DiagnosticHttpFailureHandler(log)
        {
            InnerHandler = new ApiResponseTimeoutHandler(ShortWait) { InnerHandler = new SilentServer() }
        };
        using var client = new HttpClient(diagnostics) { BaseAddress = new Uri("https://k7.test/") };

        var act = () => client.GetAsync("api/medias");

        await act.Should().ThrowAsync<TaskCanceledException>();
        log.Received(1).Write(
            LogLevel.Warning,
            "K7.Http",
            Arg.Is<string>(message => message.StartsWith("GET /api/medias timed out")),
            Arg.Any<Exception?>());
    }

    [Test]
    public async Task DiagnosticHandler_ShouldStayQuiet_WhenTheCallerCancels()
    {
        var log = Substitute.For<IClientDiagnosticLog>();
        var diagnostics = new DiagnosticHttpFailureHandler(log) { InnerHandler = new SilentServer() };
        using var client = new HttpClient(diagnostics) { BaseAddress = new Uri("https://k7.test/") };
        using var cts = new CancellationTokenSource(ShortWait);

        var act = () => client.GetAsync("api/medias", cts.Token);

        await act.Should().ThrowAsync<TaskCanceledException>();
        log.DidNotReceiveWithAnyArgs().Write(default, default!, default!, default);
    }

    [Test]
    public void AppliesTo_ShouldExemptUploadsAndSlowCalls()
    {
        using var plain = new HttpRequestMessage(HttpMethod.Get, "api/users/me");
        using var json = new HttpRequestMessage(HttpMethod.Post, "api/playlists") { Content = new StringContent("{}") };
        using var upload = new HttpRequestMessage(HttpMethod.Post, "api/avatar") { Content = new MultipartFormDataContent() };
        using var slow = new HttpRequestMessage(HttpMethod.Get, "api/admin/reports/server").AllowingSlowResponse();

        ApiRequestTimeout.AppliesTo(plain).Should().BeTrue();
        ApiRequestTimeout.AppliesTo(json).Should().BeTrue();
        ApiRequestTimeout.AppliesTo(upload).Should().BeFalse();
        ApiRequestTimeout.AppliesTo(slow).Should().BeFalse();
    }

    private static HttpClient ClientOver(DelegatingHandler handler, HttpMessageHandler server)
    {
        handler.InnerHandler = server;
        return new HttpClient(handler) { BaseAddress = new Uri("https://k7.test/") };
    }

    /// <summary>A server that accepted the connection and never answers.</summary>
    private sealed class SilentServer : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class SlowServer(TimeSpan delay) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
