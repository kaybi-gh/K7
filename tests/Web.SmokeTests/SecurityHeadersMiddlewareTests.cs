using K7.Server.Infrastructure.Configuration;
using K7.Server.Web.Middleware;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace K7.Server.Web.SmokeTests;

[TestFixture]
public class SecurityHeadersMiddlewareTests
{
    private const string DeezerPreviews = "https://*.dzcdn.net";

    private static readonly string[] _artistPictureHosts =
    [
        "https://assets.fanart.tv",
        "https://r2.theaudiodb.com",
        "https://www.theaudiodb.com"
    ];

    private static IWebHostEnvironment HostEnvironment(string name)
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(name);
        return environment;
    }

    private static string BuildPolicy(AuthenticationConfiguration? auth = null, string? environment = null) =>
        SecurityHeadersMiddleware.BuildContentSecurityPolicy(
            auth ?? new AuthenticationConfiguration(), HostEnvironment(environment ?? Environments.Production));

    /// <summary>The sources of each directive, by its name.</summary>
    private static Dictionary<string, string[]> Directives(string policy) =>
        policy.Split("; ")
            .Select(directive => directive.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(parts => parts[0], parts => parts[1..], StringComparer.Ordinal);

    [Test]
    public void BuildContentSecurityPolicy_ShouldLetTheTrackPreviewsOfDeezerPlay()
    {
        var directives = Directives(BuildPolicy());

        directives["media-src"].Should().Equal("'self'", "blob:", DeezerPreviews);
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldAllowDeezerForMediaOnly()
    {
        var directives = Directives(BuildPolicy());

        directives.Where(directive => directive.Key != "media-src")
            .SelectMany(directive => directive.Value)
            .Should().NotContain(source => source.Contains("dzcdn", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldLetThePicturesOfUnknownArtistsShow()
    {
        var directives = Directives(BuildPolicy());

        directives["img-src"].Should().Contain(_artistPictureHosts);
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldAllowTheArtistPictureHostsForPicturesOnly()
    {
        var directives = Directives(BuildPolicy());

        directives.Where(directive => directive.Key != "img-src")
            .SelectMany(directive => directive.Value)
            .Should().NotContain(source => _artistPictureHosts.Contains(source));
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldListExactlyThePictureHostsTheClientNeeds()
    {
        var directives = Directives(BuildPolicy());

        directives["img-src"].Should().Equal(
            "'self'",
            "data:",
            "blob:",
            "https://image.tmdb.org",
            "https://artworks.thetvdb.com",
            "https://coverartarchive.org",
            "https://archive.org",
            "https://*.archive.org",
            "https://commons.wikimedia.org",
            "https://upload.wikimedia.org",
            "https://assets.fanart.tv",
            "https://r2.theaudiodb.com",
            "https://www.theaudiodb.com");
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldNeverOpenADirectiveToEveryHost()
    {
        var directives = Directives(BuildPolicy());

        directives.SelectMany(directive => directive.Value)
            .Should().NotContain(source => source == "*" || source == "https:" || source == "http:");
        directives["default-src"].Should().Equal("'self'");
        directives["frame-ancestors"].Should().Equal("'none'");
        directives["base-uri"].Should().Equal("'self'");
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldKeepEvalOutOfScriptElements()
    {
        var directives = Directives(BuildPolicy());

        directives["script-src"].Should().Contain(["'wasm-unsafe-eval'", "'unsafe-eval'"]);
        directives["script-src-elem"].Should().NotContain("'wasm-unsafe-eval'");
        directives["script-src-elem"].Should().NotContain("'unsafe-eval'");
        directives["script-src-elem"].Should().Contain("'self'");
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldAllowLocalhostConnections_OnlyInDevelopment()
    {
        var production = Directives(BuildPolicy(environment: Environments.Production));
        var development = Directives(BuildPolicy(environment: Environments.Development));

        production["connect-src"].Should().NotContain(source => source.Contains("localhost", StringComparison.Ordinal));
        development["connect-src"].Should().Contain(
            ["http://localhost:*", "https://localhost:*", "ws://localhost:*", "wss://localhost:*"]);
        development["media-src"].Should().Equal(production["media-src"]);
        development["img-src"].Should().Equal(production["img-src"]);
    }

    [Test]
    public void BuildContentSecurityPolicy_ShouldAllowTheOriginOfTheIdentityProvider_WhenOidcIsEnabled()
    {
        var auth = new AuthenticationConfiguration
        {
            Oidc = new OidcAuthenticationConfiguration { Enabled = true, Authority = "https://id.example.com/realms/k7" }
        };

        var directives = Directives(BuildPolicy(auth));

        directives["connect-src"].Should().Contain("https://id.example.com");
        directives["form-action"].Should().Equal("'self'", "https://id.example.com");
    }

    [TestCase(false, "https://id.example.com")]
    [TestCase(true, "")]
    [TestCase(true, "not an address")]
    public void BuildContentSecurityPolicy_ShouldAllowNoIdentityProvider_WhenOidcIsOffOrHasNoUsableAuthority(bool enabled, string authority)
    {
        var auth = new AuthenticationConfiguration
        {
            Oidc = new OidcAuthenticationConfiguration { Enabled = enabled, Authority = authority }
        };

        var directives = Directives(BuildPolicy(auth));

        directives["form-action"].Should().Equal("'self'");
        directives["connect-src"].Should().NotContain("https://id.example.com");
    }

    [Test]
    public async Task InvokeAsync_ShouldSetTheSecurityHeaders_AndCallTheNextMiddleware()
    {
        var nextCalled = false;
        var middleware = new SecurityHeadersMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new AuthenticationConfiguration()),
            HostEnvironment(Environments.Production));
        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"].ToString().Should().Be("nosniff");
        headers["X-Frame-Options"].ToString().Should().Be("DENY");
        headers["Referrer-Policy"].ToString().Should().Be("strict-origin-when-cross-origin");
        headers["Permissions-Policy"].ToString().Should().Be("camera=(), microphone=(), geolocation=()");
        headers["Content-Security-Policy"].ToString().Should().Be(BuildPolicy());
    }
}
