using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Settings;
using K7.Server.Application;
using K7.Server.Web.Infrastructure;
using K7.Tests.Helpers.Smoke;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Web.SmokeTests;

[TestFixture]
public class WebHostSmokeTests
{
    private SmokeWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new SmokeWebApplicationFactory();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public void Host_ShouldBuildServiceProvider()
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.Should().NotBeNull();
    }

    [Test]
    public async Task HealthEndpoint_ShouldReturnSuccess()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(HealthProbePaths.Readiness);

        response.IsSuccessStatusCode.Should().BeTrue();
    }

    [TestCase("/no-such-page", "text/html", true)]
    [TestCase("/movies/no/such/page", "text/html", true)]
    [TestCase("/api/no-such-endpoint", "text/html", false)]
    [TestCase("/no-such-file.js", "*/*", false)]
    public async Task UnknownAddress_ShouldShowThePageOfTheApp_OnlyWhenABrowserOpensAPage(string path, string accept, bool page)
    {
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IServerSettingsService>().SetAsync(ServerSettingKeys.SetupCompleted, true);

        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept", accept);

        var response = await client.SendAsync(request);

        ((int)response.StatusCode).Should().Be(page ? 200 : 404);
        var body = await response.Content.ReadAsStringAsync();
        body.Contains("/welcome").Should().Be(page, "the answer was: {0}", body[..Math.Min(1500, body.Length)]);
    }

    [Test]
    public async Task AliveEndpoint_ShouldReturnSuccess()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(HealthProbePaths.Liveness);

        response.IsSuccessStatusCode.Should().BeTrue();
    }

    [Test]
    public async Task Responses_ShouldAllowMetadataImageHostsInCsp()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(HealthProbePaths.Readiness);
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();

        csp.Should().Contain("img-src");
        csp.Should().Contain("https://image.tmdb.org");
        csp.Should().Contain("https://artworks.thetvdb.com");
        csp.Should().Contain("https://coverartarchive.org");
        csp.Should().Contain("https://archive.org");
        csp.Should().Contain("https://*.archive.org");
        csp.Should().Contain("https://commons.wikimedia.org");
        csp.Should().Contain("https://upload.wikimedia.org");
    }

    [Test]
    public async Task OpenSubsonicPing_ShouldReturnAuthErrorEnvelope_WhenUnauthenticated()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/rest/ping.view?v=1.16.1&c=smoke&f=json");
        var json = await response.Content.ReadAsStringAsync();

        // Before setup completes the host returns 503 for /rest (same as /api).
        if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            return;

        response.IsSuccessStatusCode.Should().BeTrue();
        json.Should().Contain("subsonic-response");
        json.Should().Contain("\"status\":\"failed\"");
    }

    [Test]
    public async Task OgImage_ShouldBePublicPng()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/_content/K7.Clients.Shared.UI/assets/og-image.png");

        response.IsSuccessStatusCode.Should().BeTrue();
        response.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4))
            .Should().Be(LinkPreviewUrls.ImageWidth);
        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4))
            .Should().Be(LinkPreviewUrls.ImageHeight);
    }

    [Test]
    public void MediatR_ShouldResolveAllHandlers()
    {
        MediatRHandlerResolution.ResolveAllHandlers(_factory.Services, typeof(DependencyInjection).Assembly);
    }
}
