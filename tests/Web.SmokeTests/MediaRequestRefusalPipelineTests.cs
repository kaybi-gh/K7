using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Identity;
using K7.Server.Web.Services;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Services;
using K7.Tests.Helpers.Smoke;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace K7.Server.Web.SmokeTests;

/// <summary>
/// A request over quota, sent the way each screen sends it, through the whole pipeline of the
/// host (authentication, exception handler, compression, JSON options), in Development and in
/// Production: the answer must be a 422 whose detail is the code, and the client reader must
/// hand that code to the screen. The metadata providers are stubbed; nothing else is.
/// </summary>
[TestFixture("Development")]
[TestFixture("Production")]
public class MediaRequestRefusalPipelineTests(string environment)
{
    private const string Movie = "10";
    private const string OtherMovie = "11";
    private const string Show = "1399";
    private const string FollowedShow = "1400";
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Album = "48117b82-8a7b-3fe1-9a8a-4ee5e0c5a3a8";

    private SmokeWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _app = null!;
    private string _userKey = null!;
    private Guid _pendingOfOther;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var provider = Substitute.For<IExternalCatalogProvider>();
        provider.ProviderName.Returns("tmdb");
        AddTitle(provider, MediaType.Movie, Movie, "Dune");
        AddTitle(provider, MediaType.Movie, OtherMovie, "Arrival");
        AddSerie(provider, Show, "Glass Orchard");
        AddSerie(provider, FollowedShow, "Copper Line");

        var music = Substitute.For<IExternalMusicCatalogProvider>();
        music.ProviderName.Returns("musicbrainz");
        var artist = new ExternalTitle(MediaType.MusicArtist, Artist, "Daft Punk", null, null, null, null, null);
        music.GetDetailsAsync(MediaType.MusicArtist, Artist, Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(artist, [], null, null, null, null, null));
        var album = new ExternalTitle(
            MediaType.MusicAlbum, Album, "Discovery", 2001, null, null, null, null,
            Subtitle: "Daft Punk", ReleaseKind: MusicReleaseKinds.Album, ParentExternalId: Artist);
        music.GetDetailsAsync(MediaType.MusicAlbum, Album, Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(album, [], null, null, null, null, null, Tracks: [new ExternalTrack(1, "One More Time", 320)]));

        _factory = new SmokeWebApplicationFactory();
        _app = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureTestServices(services =>
            {
                // The role of the caller comes from its principal: the real current user.
                services.RemoveAll<IUser>();
                services.AddScoped<IUser, CurrentUser>();
                services.RemoveAll<IExternalCatalogProvider>();
                services.AddSingleton(provider);
                services.RemoveAll<IExternalMusicCatalogProvider>();
                services.AddSingleton(music);
            });
        });

        await SeedAsync();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _app.Dispose();
        _factory.Dispose();
    }

    private static void AddTitle(IExternalCatalogProvider provider, MediaType mediaType, string id, string title)
    {
        var summary = new ExternalTitle(mediaType, id, title, 2024, null, null, null, 7.5);
        provider.GetDetailsAsync(mediaType, id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(summary, ["Drama"], null, 100, null, null, null));
    }

    private static void AddSerie(IExternalCatalogProvider provider, string id, string title)
    {
        var summary = new ExternalTitle(MediaType.Serie, id, title, 2020, null, null, null, 8.1);
        provider.GetDetailsAsync(MediaType.Serie, id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(
                summary, ["Drama"], null, 50, null, "121361", null,
                Seasons: [new ExternalSeason(1, "Season 1", 10, null, null), new ExternalSeason(2, "Season 2", 10, null, null)]));
    }

    // The client the browser uses, over the test server: what the screen gets.
    private K7ServerService CreateClient()
    {
        var http = _app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost/")
        });
        http.DefaultRequestHeaders.Add(ApiKeyAuthenticationDefaults.HeaderName, _userKey);
        http.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, br");
        return new K7ServerService(http);
    }

    private static IEnumerable<TestCaseData> Sends()
    {
        yield return new TestCaseData("POST", $"api/media-requests/Movie/{Movie}", null).SetName("{m}_Movie");
        yield return new TestCaseData("POST", $"api/media-requests/Movie/{Movie}", new MediaRequestOptions()).SetName("{m}_MovieFromTheDialog");
        yield return new TestCaseData("POST", $"api/media-requests/Serie/{Show}", new MediaRequestOptions { Seasons = [1, 2] }).SetName("{m}_SeasonsFromTheDialog");
        yield return new TestCaseData("POST", $"api/media-requests/Serie/{Show}", new MediaRequestOptions { WholeSeries = true }).SetName("{m}_WholeSeries");
        yield return new TestCaseData("POST", $"api/media-requests/MusicArtist/{Artist}", new MediaRequestOptions { ReleaseKinds = [MusicReleaseKinds.Album] }).SetName("{m}_Artist");
        yield return new TestCaseData("POST", $"api/media-requests/MusicAlbum/{Album}", null).SetName("{m}_Album");
    }

    [TestCaseSource(nameof(Sends))]
    public async Task Request_ShouldAnswerTheQuotaCode_ThroughTheWholePipeline(string method, string path, MediaRequestOptions? options)
    {
        var client = CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (options is not null)
            request.Content = JsonContent.Create(options);

        using var response = await client.HttpClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "body: {0}", body);
        response.Content.Headers.ContentType!.MediaType.Should().BeOneOf("application/json", "application/problem+json");
        response.Content.Headers.ContentEncoding.Should().BeEmpty("a refusal is a POST answer, never compressed");
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("detail").GetString().Should().Be(MediaRequestErrorCodes.QuotaExceeded);
    }

    [Test]
    public async Task Client_ShouldReadTheQuotaCode_ForEveryWayARequestIsSent()
    {
        var client = CreateClient();

        (await client.CreateMediaRequestAsync(MediaType.Movie, Movie)).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "a movie in one click");
        (await client.CreateMediaRequestAsync(MediaType.Movie, Movie, new MediaRequestOptions())).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "a movie through the dialog");
        (await client.CreateSerieRequestAsync(Show, new MediaRequestOptions { Seasons = [1] })).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "seasons from the dialog or the series page");
        (await client.CreateArtistRequestAsync(Artist, new MediaRequestOptions { ReleaseKinds = [MusicReleaseKinds.Album] })).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "an artist");
        (await client.CreateMediaRequestAsync(MediaType.MusicAlbum, Album)).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "an album");
        (await client.JoinMediaRequestAsync(_pendingOfOther)).ErrorCode
            .Should().Be(MediaRequestErrorCodes.QuotaExceeded, "a voice on the request of someone else");
    }

    [Test]
    public async Task Client_ShouldReadTheCodeOfARefusedFollow()
    {
        // A follow costs nothing: its refusal is the kind the series already has.
        var client = CreateClient();

        var follow = await client.FollowSerieAsync(FollowedShow, new SerieFollowRequest { FollowUpcomingSeasons = true });

        follow.ErrorCode.Should().Be(MediaRequestErrorCodes.AlreadyRequested);
    }

    private async Task SeedAsync()
    {
        using var scope = _app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var settings = scope.ServiceProvider.GetRequiredService<IServerSettingsService>();
        var discovery = scope.ServiceProvider.GetRequiredService<IDiscoverySettingsService>();
        var apiKeys = scope.ServiceProvider.GetRequiredService<IApiKeyService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        await settings.SetAsync(ServerSettingKeys.SetupCompleted, true);
        await discovery.SetAsync(new DiscoverySettingsDto
        {
            DiscoverEnabled = true,
            RequestsEnabled = true,
            MovieQuotaLimit = 1,
            SerieQuotaLimit = 1,
            MusicQuotaLimit = 1,
            ArtistQuotaLimit = 1
        });

        // A member: the role of its identity gives it the capabilities of requests.
        var memberId = await AddMemberAsync(userManager, context, "member");
        var otherId = await AddMemberAsync(userManager, context, "other");

        var (fullKey, keyHash, keyPrefix) = apiKeys.GenerateKey();
        context.ApiKeys.Add(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = "member",
            KeyHash = keyHash,
            KeyPrefix = keyPrefix,
            Scope = ApiKeyScope.Write,
            CreatedByUserId = memberId
        });
        _userKey = fullKey;

        // Each quota of the member is used up by one request of the kind.
        var now = DateTimeOffset.UtcNow;
        context.MediaRequests.Add(Request(memberId, MediaType.Movie, "tmdb", "900", now));
        context.MediaRequests.Add(Request(memberId, MediaType.Serie, "tmdb", "901", now, seasons: "1"));
        context.MediaRequests.Add(Request(memberId, MediaType.MusicAlbum, "musicbrainz", "0b9a1a2e-7a54-4a2d-8f42-1c0d6a5d8e90", now));
        context.MediaRequests.Add(Request(memberId, MediaType.MusicArtist, "musicbrainz", "5c2d3b8e-0f1a-4c6e-9d7b-2a3e4f5a6b70", now));

        // Someone else waits for another movie: the member may add a voice, over quota.
        var pending = Request(otherId, MediaType.Movie, "tmdb", OtherMovie, now);
        pending.AddRequester(otherId, now);
        context.MediaRequests.Add(pending);
        _pendingOfOther = pending.Id;

        // The series that is already followed for its upcoming seasons.
        context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = otherId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = FollowedShow,
            Title = "Copper Line",
            IsActive = true,
            ActivatedAt = now
        });

        await context.SaveChangesAsync(CancellationToken.None);
    }

    private static async Task<Guid> AddMemberAsync(UserManager<ApplicationUser> userManager, IApplicationDbContext context, string userName)
    {
        var identity = new ApplicationUser { UserName = $"{userName}-{Guid.NewGuid():N}" };
        (await userManager.CreateAsync(identity)).Succeeded.Should().BeTrue();
        (await userManager.AddToRoleAsync(identity, Roles.User)).Succeeded.Should().BeTrue();

        var user = new User { Id = Guid.NewGuid(), IdentityUserId = identity.Id, DisplayName = userName };
        context.Users.Add(user);
        return user.Id;
    }

    private static MediaRequest Request(
        Guid userId, MediaType mediaType, string providerName, string externalId, DateTimeOffset at, string? seasons = null) => new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MediaType = mediaType,
            ProviderName = providerName,
            ExternalId = externalId,
            Title = $"Title {externalId}",
            Status = MediaRequestStatus.Pending,
            RequestedAt = at,
            Seasons = seasons
        };
}
