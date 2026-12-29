using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Web.Services;
using K7.Tests.Helpers.Smoke;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace K7.Server.Web.SmokeTests;

/// <summary>
/// End to end: who may call the discovery, media request, wish and collection routes. Callers sign in
/// with an API key, whose scope gives the role: Admin an administrator, Write a user, Read a guest.
/// </summary>
[TestFixture]
public class DiscoveryApiAuthorizationTests
{
    private const string ImportNotifications = "/api/media-requests/import-notifications";
    private const string Availability = "/api/discovery/availability";
    private const string RequestId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

    private static readonly (string Method, string Route)[] _adminRoutes =
    [
        ("GET", "/api/admin/discovery"),
        ("PUT", "/api/admin/discovery"),
        ("GET", "/api/admin/discovery/preferences"),
        ("PUT", "/api/admin/discovery/preferences"),
        ("DELETE", "/api/admin/discovery/preferences"),
        ("POST", "/api/admin/discovery/arr-options"),
        ("PUT", "/api/discovery/card"),
        ("GET", "/api/admin/media-requests"),
        ("GET", "/api/admin/media-requests/page"),
        ("POST", $"/api/admin/media-requests/{RequestId}/approve"),
        ("POST", $"/api/admin/media-requests/{RequestId}/decline"),
        ("GET", $"/api/admin/media-requests/users/{RequestId}"),
        ("PUT", $"/api/admin/media-requests/users/{RequestId}"),
        ("GET", "/api/admin/media-requests/destinations"),
        ("PUT", "/api/admin/media-requests/destinations/Movie"),
        ("POST", $"/api/admin/media-requests/series-follows/{RequestId}/approve"),
        ("GET", "/api/admin/media-issues"),
        ("POST", $"/api/admin/media-issues/{RequestId}/resolve"),
        ("POST", $"/api/admin/media-issues/{RequestId}/dismiss"),
        ("POST", $"/api/admin/media-issues/{RequestId}/reopen"),
        ("DELETE", $"/api/admin/media-issues/{RequestId}"),
        ("GET", "/api/admin/stats/discovery"),
        ("POST", ImportNotifications)
    ];

    private static readonly (string Method, string Route)[] _userRoutes =
    [
        ("GET", "/api/discovery/titles/Movie/10"),
        ("GET", "/api/discovery/albums/album-1/previews"),
        ("GET", "/api/discovery/persons/10"),
        ("GET", $"/api/media-requests/destinations/{RequestId}/profiles"),
        ("GET", "/api/discovery/search?q=dune"),
        ("GET", "/api/discovery/browse/Movie"),
        ("GET", "/api/discovery/genres/Movie"),
        ("GET", "/api/discovery/rows"),
        ("GET", "/api/discovery/rows?mediaType=Serie"),
        ("GET", "/api/discovery/music-rows"),
        ("GET", "/api/discovery/preferences"),
        ("PUT", "/api/discovery/preferences"),
        ("DELETE", "/api/discovery/preferences"),
        ("PUT", "/api/discovery/visibility"),
        ("DELETE", "/api/discovery/visibility"),
        ("GET", "/api/stats/discovery"),
        ("POST", "/api/media-requests/Movie/10"),
        ("DELETE", $"/api/media-requests/{RequestId}"),
        ("POST", $"/api/media-requests/{RequestId}/join"),
        ("DELETE", $"/api/media-requests/{RequestId}/follow"),
        ("GET", $"/api/media-requests/{RequestId}/progress"),
        ("POST", "/api/media-requests/series/10/follows"),
        ("DELETE", $"/api/media-requests/series/follows/{RequestId}"),
        ("GET", $"/api/media-requests/series/{RequestId}/options"),
        ("GET", "/api/users/me/media-requests"),
        ("GET", "/api/users/me/media-requests/page"),
        ("GET", "/api/users/me/media-requests/news"),
        ("POST", "/api/users/me/media-requests/seen"),
        ("POST", "/api/media-issues"),
        ("DELETE", $"/api/media-issues/{RequestId}"),
        ("GET", "/api/users/me/media-issues"),
        ("GET", "/api/users/me/wishes"),
        ("PUT", "/api/users/me/wishes/Movie/10"),
        ("DELETE", "/api/users/me/wishes/Movie/10"),
        ("GET", $"/api/users/me/wishes/medias/{RequestId}"),
        ("PUT", $"/api/users/me/wishes/medias/{RequestId}"),
        ("DELETE", $"/api/users/me/wishes/medias/{RequestId}"),
        ("GET", $"/api/users/me/wishes/medias/{RequestId}/lists"),
        ("POST", $"/api/collections/{RequestId}/titles"),
        ("POST", $"/api/collections/{RequestId}/default"),
        ("PUT", $"/api/collections/{RequestId}/hidden")
    ];

    private SmokeWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _app = null!;
    private string _adminKey = null!;
    private string _userKey = null!;
    private string _guestKey = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _factory = new SmokeWebApplicationFactory();

        // The smoke factory replaces the current user with a fixed one. The role of a caller
        // comes from its principal, so these tests need the real one.
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUser>();
            services.AddScoped<IUser, CurrentUser>();
        }));
        await SeedAsync();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _app.Dispose();
        _factory.Dispose();
    }

    private HttpClient CreateCaller(string? apiKey = null)
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        if (apiKey is not null)
            client.DefaultRequestHeaders.Add(ApiKeyAuthenticationDefaults.HeaderName, apiKey);

        return client;
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, string method, string route)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), route);
        if (method is "POST" or "PUT")
            request.Content = JsonContent.Create(new { });

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<int> ReadQueuedAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("queued").GetInt32();
    }

    [Test]
    public async Task Collections_ShouldAnswer_WhenOnlyThePageIsAsked()
    {
        // What the clients send: the filters of the list are left out, none of them is required.
        var client = CreateCaller(_userKey);

        (await SendAsync(client, "GET", "/api/collections?pageNumber=1&pageSize=20"))
            .Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AdminRoutes_ShouldAnswerUnauthorized_WhenTheCallerIsAnonymous()
    {
        var client = CreateCaller();

        foreach (var (method, route) in _adminRoutes)
        {
            (await SendAsync(client, method, route))
                .Should().Be(HttpStatusCode.Unauthorized, "{0} {1} is closed to an anonymous caller", method, route);
        }
    }

    [Test]
    public async Task AdminRoutes_ShouldAnswerForbidden_WhenTheCallerIsAUser()
    {
        var client = CreateCaller(_userKey);

        foreach (var (method, route) in _adminRoutes)
        {
            (await SendAsync(client, method, route))
                .Should().Be(HttpStatusCode.Forbidden, "{0} {1} is for administrators only", method, route);
        }
    }

    [Test]
    public async Task AdminRoutes_ShouldAnswerForbidden_WhenTheCallerIsAGuest()
    {
        var client = CreateCaller(_guestKey);

        foreach (var (method, route) in _adminRoutes)
        {
            (await SendAsync(client, method, route))
                .Should().Be(HttpStatusCode.Forbidden, "{0} {1} is for administrators only", method, route);
        }
    }

    [Test]
    public async Task AdminRoutes_ShouldLetAnAdministratorIn()
    {
        var client = CreateCaller(_adminKey);

        var settings = await client.GetAsync("/api/admin/discovery");
        var requests = await client.GetAsync("/api/admin/media-requests");
        var issues = await client.GetAsync("/api/admin/media-issues");

        settings.StatusCode.Should().Be(HttpStatusCode.OK);
        requests.StatusCode.Should().Be(HttpStatusCode.OK);
        issues.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task UserRoutes_ShouldAnswerUnauthorized_WhenTheCallerIsAnonymous()
    {
        var client = CreateCaller();

        foreach (var (method, route) in _userRoutes.Append(("GET", Availability)))
        {
            (await SendAsync(client, method, route))
                .Should().Be(HttpStatusCode.Unauthorized, "{0} {1} is closed to an anonymous caller", method, route);
        }
    }

    [Test]
    public async Task UserRoutes_ShouldAnswerForbidden_WhenTheCallerIsAGuest()
    {
        var client = CreateCaller(_guestKey);

        foreach (var (method, route) in _userRoutes)
        {
            (await SendAsync(client, method, route))
                .Should().Be(HttpStatusCode.Forbidden, "{0} {1} is closed to a guest", method, route);
        }
    }

    [Test]
    public async Task UserRoutes_ShouldLetAUserIn()
    {
        var client = CreateCaller(_userKey);

        var requests = await client.GetAsync("/api/users/me/media-requests");
        var wishes = await client.GetAsync("/api/users/me/wishes");
        var issues = await client.GetAsync("/api/users/me/media-issues");
        var news = await client.GetAsync("/api/users/me/media-requests/news");
        var seen = await client.PostAsync("/api/users/me/media-requests/seen", content: null);

        requests.StatusCode.Should().Be(HttpStatusCode.OK);
        wishes.StatusCode.Should().Be(HttpStatusCode.OK);
        issues.StatusCode.Should().Be(HttpStatusCode.OK);
        news.StatusCode.Should().Be(HttpStatusCode.OK);
        seen.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task Rows_ShouldTakeTheKindTheAppSends_AndRefuseMusic()
    {
        var client = CreateCaller(_userKey);

        // The address the app sends for the movies and the series tabs; the music has its own rows.
        var movies = await client.GetAsync("/api/discovery/rows?mediaType=Movie");
        var series = await client.GetAsync("/api/discovery/rows?mediaType=Serie");
        var music = await client.GetAsync("/api/discovery/rows?mediaType=MusicAlbum");

        // The address is understood: the handler answers (the page is off on a new server), the
        // kind is not refused as a bad request.
        movies.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        series.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        music.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Availability_ShouldAnswerAGuest_WithEverythingOff()
    {
        var client = CreateCaller(_guestKey);

        var response = await client.GetAsync(Availability);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var switches = body.RootElement.EnumerateObject()
            .Where(property => property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            .ToList();
        switches.Should().NotBeEmpty();
        switches.Should().OnlyContain(property => property.Value.ValueKind == JsonValueKind.False, "a guest may use nothing of discovery");
    }

    [Test]
    public async Task ImportNotifications_ShouldAnswerUnauthorized_WhenTheApiKeyIsUnknown()
    {
        var client = CreateCaller("k7_this-key-was-never-issued-by-the-server");

        var response = await client.PostAsJsonAsync(ImportNotifications, new { eventType = "Test" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ImportNotifications_ShouldAnswerUnauthorized_WhenTheApiKeyIsInTheAddress()
    {
        // The key is read from the X-Api-Key header: outside /rest it is never read from the address.
        var client = CreateCaller();

        var response = await client.PostAsJsonAsync($"{ImportNotifications}?apiKey={_adminKey}", new { eventType = "Test" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ImportNotifications_ShouldAcceptAndIgnoreTheConnectionTest_WhenTheApiKeyIsAnAdministratorOne()
    {
        var client = CreateCaller(_adminKey);

        var response = await client.PostAsJsonAsync(ImportNotifications, new { eventType = "Test" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadQueuedAsync(response)).Should().Be(0);
    }

    [Test]
    public async Task ImportNotifications_ShouldQueueNothing_WhenTheImportedFileIsOutsideEveryLibrary()
    {
        var client = CreateCaller(_adminKey);

        var response = await client.PostAsJsonAsync(
            ImportNotifications,
            new { eventType = "Download", movieFile = new { path = "/nowhere/Dune (2021)/Dune.mkv" } });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadQueuedAsync(response)).Should().Be(0);
    }

    [Test]
    public void DiscoveryRoutes_ShouldRequireTheirPolicy_AndNeverAllowAnonymousAccess()
    {
        // A route added to these families must be listed here with who may call it.
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GET /api/discovery/availability"] = Policies.GuestOrAbove,
            ["GET /api/discovery/card"] = Policies.GuestOrAbove,
            ["PUT /api/discovery/card"] = Policies.AdminOnly,
            ["POST /api/discovery/card/picture"] = Policies.AdminOnly,
            ["GET /api/discovery/titles/{mediaType}/{externalId}"] = Policies.UserOrAbove,
            ["GET /api/discovery/series/{serieId:guid}/linked-movies"] = Policies.UserOrAbove,
            ["GET /api/discovery/albums/{externalId}/previews"] = Policies.UserOrAbove,
            ["GET /api/discovery/persons/{externalId}"] = Policies.UserOrAbove,
            ["GET /api/discovery/search"] = Policies.UserOrAbove,
            ["GET /api/discovery/browse/{mediaType}"] = Policies.UserOrAbove,
            ["GET /api/discovery/genres/{mediaType}"] = Policies.UserOrAbove,
            ["GET /api/discovery/rows"] = Policies.UserOrAbove,
            ["GET /api/discovery/music-rows"] = Policies.UserOrAbove,
            ["GET /api/discovery/preferences"] = Policies.UserOrAbove,
            ["PUT /api/discovery/preferences"] = Policies.UserOrAbove,
            ["DELETE /api/discovery/preferences"] = Policies.UserOrAbove,
            ["PUT /api/discovery/visibility"] = Policies.UserOrAbove,
            ["DELETE /api/discovery/visibility"] = Policies.UserOrAbove,
            ["POST /api/media-requests/{mediaType}/{externalId}"] = Policies.UserOrAbove,
            ["DELETE /api/media-requests/{id:guid}"] = Policies.UserOrAbove,
            ["POST /api/media-requests/{id:guid}/join"] = Policies.UserOrAbove,
            ["DELETE /api/media-requests/{id:guid}/follow"] = Policies.UserOrAbove,
            ["GET /api/media-requests/{id:guid}/progress"] = Policies.UserOrAbove,
            ["POST /api/media-requests/import-notifications"] = Policies.AdminOnly,
            ["POST /api/media-requests/series/{externalId}/follows"] = Policies.UserOrAbove,
            ["DELETE /api/media-requests/series/follows/{id:guid}"] = Policies.UserOrAbove,
            ["GET /api/media-requests/series/{serieId:guid}/options"] = Policies.UserOrAbove,
            ["GET /api/users/me/media-requests"] = Policies.UserOrAbove,
            ["GET /api/users/me/media-requests/page"] = Policies.UserOrAbove,
            ["GET /api/users/me/media-requests/news"] = Policies.UserOrAbove,
            ["POST /api/users/me/media-requests/seen"] = Policies.UserOrAbove,
            ["POST /api/media-issues"] = Policies.UserOrAbove,
            ["DELETE /api/media-issues/{id:guid}"] = Policies.UserOrAbove,
            ["GET /api/users/me/media-issues"] = Policies.UserOrAbove,
            ["GET /api/users/me/wishes"] = Policies.UserOrAbove,
            ["PUT /api/users/me/wishes/{mediaType}/{externalId}"] = Policies.UserOrAbove,
            ["DELETE /api/users/me/wishes/{mediaType}/{externalId}"] = Policies.UserOrAbove,
            ["GET /api/users/me/wishes/medias/{mediaId:guid}"] = Policies.UserOrAbove,
            ["PUT /api/users/me/wishes/medias/{mediaId:guid}"] = Policies.UserOrAbove,
            ["DELETE /api/users/me/wishes/medias/{mediaId:guid}"] = Policies.UserOrAbove,
            ["GET /api/users/me/wishes/medias/{mediaId:guid}/lists"] = Policies.UserOrAbove,
            ["GET /api/collections"] = Policies.GuestOrAbove,
            ["POST /api/collections"] = Policies.UserOrAbove,
            ["GET /api/collections/{id}"] = Policies.GuestOrAbove,
            ["PUT /api/collections/{id}"] = Policies.UserOrAbove,
            ["DELETE /api/collections/{id}"] = Policies.UserOrAbove,
            ["POST /api/collections/{id}/evaluate"] = Policies.UserOrAbove,
            ["POST /api/collections/{id}/cover"] = Policies.UserOrAbove,
            ["DELETE /api/collections/{id}/cover"] = Policies.UserOrAbove,
            ["GET /api/collections/{collectionId}/items"] = Policies.GuestOrAbove,
            ["POST /api/collections/{collectionId}/items"] = Policies.UserOrAbove,
            ["DELETE /api/collections/{collectionId}/items/{itemId}"] = Policies.UserOrAbove,
            ["POST /api/collections/{collectionId:guid}/titles"] = Policies.UserOrAbove,
            ["POST /api/collections/{id:guid}/default"] = Policies.UserOrAbove,
            ["PUT /api/collections/{id:guid}/hidden"] = Policies.UserOrAbove,
            ["GET /api/admin/discovery"] = Policies.AdminOnly,
            ["PUT /api/admin/discovery"] = Policies.AdminOnly,
            ["GET /api/admin/discovery/preferences"] = Policies.AdminOnly,
            ["PUT /api/admin/discovery/preferences"] = Policies.AdminOnly,
            ["DELETE /api/admin/discovery/preferences"] = Policies.AdminOnly,
            ["POST /api/admin/discovery/arr-options"] = Policies.AdminOnly,
            ["GET /api/admin/media-requests"] = Policies.AdminOnly,
            ["GET /api/admin/media-requests/page"] = Policies.AdminOnly,
            ["POST /api/admin/media-requests/{id:guid}/approve"] = Policies.AdminOnly,
            ["POST /api/admin/media-requests/{id:guid}/decline"] = Policies.AdminOnly,
            ["GET /api/admin/media-requests/users/{userId:guid}"] = Policies.AdminOnly,
            ["PUT /api/admin/media-requests/users/{userId:guid}"] = Policies.AdminOnly,
            ["GET /api/admin/media-requests/destinations"] = Policies.AdminOnly,
            ["PUT /api/admin/media-requests/destinations/{mediaType}"] = Policies.AdminOnly,
            ["GET /api/media-requests/destinations/{libraryId:guid}/profiles"] = Policies.UserOrAbove,
            ["POST /api/admin/media-requests/series-follows/{id:guid}/approve"] = Policies.AdminOnly,
            ["GET /api/admin/media-issues"] = Policies.AdminOnly,
            ["POST /api/admin/media-issues/{id:guid}/resolve"] = Policies.AdminOnly,
            ["POST /api/admin/media-issues/{id:guid}/dismiss"] = Policies.AdminOnly,
            ["POST /api/admin/media-issues/{id:guid}/reopen"] = Policies.AdminOnly,
            ["DELETE /api/admin/media-issues/{id:guid}"] = Policies.AdminOnly
        };

        var routes = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => IsDiscoveryRoute(endpoint.RoutePattern.RawText))
            .ToArray();

        var actual = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var endpoint in routes)
        {
            endpoint.Metadata.GetMetadata<IAllowAnonymous>()
                .Should().BeNull("{0} must not allow anonymous access", endpoint.RoutePattern.RawText);

            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(data => data.Policy)
                .Where(policy => !string.IsNullOrEmpty(policy))
                .Distinct(StringComparer.Ordinal);
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                actual[$"{method} {endpoint.RoutePattern.RawText}"] = string.Join(",", policies);
        }

        actual.Should().BeEquivalentTo(expected);
    }

    private static bool IsDiscoveryRoute(string? template)
    {
        if (string.IsNullOrEmpty(template))
            return false;

        string[] families =
        [
            "/api/discovery",
            "/api/media-requests",
            "/api/media-issues",
            "/api/users/me/media-requests",
            "/api/users/me/media-issues",
            "/api/users/me/wishes",
            "/api/collections",
            "/api/admin/discovery",
            "/api/admin/media-requests",
            "/api/admin/media-issues"
        ];
        return families.Any(family =>
            template.Equals(family, StringComparison.OrdinalIgnoreCase)
            || template.StartsWith(family + "/", StringComparison.OrdinalIgnoreCase));
    }

    private async Task SeedAsync()
    {
        using var scope = _app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var settings = scope.ServiceProvider.GetRequiredService<IServerSettingsService>();
        var apiKeys = scope.ServiceProvider.GetRequiredService<IApiKeyService>();

        await settings.SetAsync(ServerSettingKeys.SetupCompleted, true);

        // A key answers for the account that created it: the scope of the key gives the role.
        var ownerId = Guid.NewGuid();
        context.Users.Add(new User { Id = ownerId, IdentityUserId = "smoke-discovery-owner", DisplayName = "owner" });

        _adminKey = AddKey(context, apiKeys, ownerId, "arr", ApiKeyScope.Admin);
        _userKey = AddKey(context, apiKeys, ownerId, "user", ApiKeyScope.Write);
        _guestKey = AddKey(context, apiKeys, ownerId, "guest", ApiKeyScope.Read);

        await context.SaveChangesAsync(CancellationToken.None);
    }

    private static string AddKey(
        IApplicationDbContext context, IApiKeyService apiKeys, Guid ownerId, string name, ApiKeyScope scope)
    {
        var (fullKey, keyHash, keyPrefix) = apiKeys.GenerateKey();
        context.ApiKeys.Add(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = name,
            KeyHash = keyHash,
            KeyPrefix = keyPrefix,
            Scope = scope,
            CreatedByUserId = ownerId
        });
        return fullKey;
    }
}
