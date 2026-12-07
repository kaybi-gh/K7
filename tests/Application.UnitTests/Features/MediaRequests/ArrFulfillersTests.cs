using System.Net;
using System.Text;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Libraries.Commands.IndexLibraryPaths;
using K7.Server.Application.Features.MediaRequests.Commands.NotifyMediaImported;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using MediatR;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class ArrFulfillersTests
{
    private ArrStubHandler _http = null!;
    private IDiscoverySettingsService _settings = null!;
    private ConfiguredFulfillerSource _source = null!;
    private IMediaRequestFulfiller _radarr = null!;
    private IMediaRequestFulfiller _sonarr = null!;
    private ArrApiClient _api = null!;

    [SetUp]
    public async Task SetUp()
    {
        _http = new ArrStubHandler();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_http, disposeHandler: false));

        _settings = Substitute.For<IDiscoverySettingsService>();
        Use(Settings());

        _api = new ArrApiClient(factory);
        _source = new ConfiguredFulfillerSource(_settings, [new RadarrFulfiller(_api), new SonarrFulfiller(_api)]);
        _radarr = (await _source.FindForAsync(MediaType.Movie))!;
        _sonarr = (await _source.FindForAsync(MediaType.Serie))!;
    }

    private static MediaServiceDto Service(string id, string kind, string baseUrl, string apiKey) =>
        new() { Id = id, Kind = kind, Name = id, BaseUrl = baseUrl, ApiKey = apiKey };

    private static DiscoverySettingsDto Settings() => new()
    {
        Services =
        [
            Service("radarr", MediaServiceKinds.Radarr, "http://radarr:7878", "radarr-key"),
            Service("sonarr", MediaServiceKinds.Sonarr, "http://sonarr:8989/", "sonarr-key")
        ],
        MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/movies" },
        SerieRoute = new MediaServiceRouteDto { ServiceId = "sonarr", QualityProfileId = 6, RootFolderPath = "/tv" }
    };

    private void Use(DiscoverySettingsDto settings) =>
        _settings.GetAsync(Arg.Any<CancellationToken>()).Returns(settings);

    [TearDown]
    public void TearDown() => _http.Dispose();

    private static FulfillmentTarget Movie(string? tmdbId = "603") =>
        new(MediaType.Movie, "The Matrix", 1999, tmdbId, null, null);

    private static FulfillmentTarget Serie(string? tvdbId = "371980") =>
        new(MediaType.Serie, "Severance", 2022, "95396", tvdbId, null);

    [Test]
    public void FindFor_ShouldGiveTheServiceChosenForTheKindOfTitle()
    {
        _radarr.Name.Should().Be("radarr");
        _radarr.Supports(MediaType.Movie).Should().BeTrue();
        _radarr.Supports(MediaType.Serie).Should().BeFalse();
        _sonarr.Name.Should().Be("sonarr");
        _sonarr.Supports(MediaType.Serie).Should().BeTrue();
        _sonarr.Supports(MediaType.Movie).Should().BeFalse();
    }

    [Test]
    public async Task FindFor_ShouldGiveNothing_WhenNoServiceIsChosenOrItsRouteIsHalfFilled()
    {
        Use(Settings() with
        {
            MovieRoute = new MediaServiceRouteDto { QualityProfileId = 4, RootFolderPath = "/movies" },
            SerieRoute = new MediaServiceRouteDto { ServiceId = "sonarr", QualityProfileId = 0, RootFolderPath = "/tv" }
        });

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.Serie)).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldGiveNothing_WhenTheChosenServiceIsGoneOrCannotFetchThatKind()
    {
        Use(Settings() with
        {
            MovieRoute = new MediaServiceRouteDto { ServiceId = "sonarr", QualityProfileId = 4, RootFolderPath = "/movies" },
            SerieRoute = new MediaServiceRouteDto { ServiceId = "deleted", QualityProfileId = 6, RootFolderPath = "/tv" }
        });

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.Serie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.MusicAlbum)).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldGiveNothing_WhenNoDriverKnowsTheKindOfTheService()
    {
        Use(Settings() with
        {
            Services = [Service("holyarrs", "holyarrs", "http://holyarrs", "key")],
            MovieRoute = new MediaServiceRouteDto { ServiceId = "holyarrs", QualityProfileId = 1, RootFolderPath = "/movies" }
        });

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindByNameAsync("holyarrs")).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldTalkToTheChosenInstance_WhenTwoServicesHaveTheSameKind()
    {
        var settings = Settings();
        Use(settings with
        {
            Services = [.. settings.Services, Service("radarr-2", MediaServiceKinds.Radarr, "http://radarr-4k:7878", "second-key")],
            MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr-2", QualityProfileId = 9, RootFolderPath = "/movies-4k" }
        });
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/movie/lookup/tmdb?tmdbId=603", """{"title":"The Matrix","tmdbId":603}""");
        _http.Respond(HttpMethod.Post, "/api/v3/movie", """{"id":12,"tmdbId":603}""", HttpStatusCode.Created);

        var fulfiller = await _source.FindForAsync(MediaType.Movie);
        await fulfiller!.SubmitAsync(Movie());

        fulfiller.Name.Should().Be("radarr-2");
        var post = _http.Requests.Single(r => r.Method == HttpMethod.Post);
        post.ApiKey.Should().Be("second-key");
        var body = JsonDocument.Parse(post.Body!).RootElement;
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(9);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/movies-4k");
    }

    [Test]
    public async Task FindByName_ShouldStillReachAService_WhenItNoLongerTakesRequests()
    {
        Use(Settings() with { MovieRoute = new MediaServiceRouteDto() });
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":true}""");

        var fulfiller = await _source.FindByNameAsync("radarr");
        var progress = await fulfiller!.GetProgressAsync("12");

        (await fulfiller.IsConfiguredAsync()).Should().BeFalse();
        progress.Should().NotBeNull();
        (await _source.FindByNameAsync("unknown")).Should().BeNull();
    }

    [Test]
    public async Task Radarr_Submit_ShouldAddTheMovieWithTheChosenProfileAndFolder_AndSearchIt()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/movie/lookup/tmdb?tmdbId=603", """{"title":"The Matrix","tmdbId":603,"titleSlug":"the-matrix-603","images":[{"coverType":"poster"}]}""");
        _http.Respond(HttpMethod.Post, "/api/v3/movie", """{"id":12,"tmdbId":603}""", HttpStatusCode.Created);

        var reference = await _radarr.SubmitAsync(Movie());

        reference.Should().Be("12");
        var post = _http.Requests.Single(r => r.Method == HttpMethod.Post);
        post.ApiKey.Should().Be("radarr-key");
        var body = JsonDocument.Parse(post.Body!).RootElement;
        body.GetProperty("tmdbId").GetInt32().Should().Be(603);
        body.GetProperty("titleSlug").GetString().Should().Be("the-matrix-603", "fields of the lookup answer are sent back untouched");
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(4);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/movies");
        body.GetProperty("monitored").GetBoolean().Should().BeTrue();
        body.GetProperty("addOptions").GetProperty("searchForMovie").GetBoolean().Should().BeTrue();
    }

    [Test]
    public async Task Radarr_Submit_ShouldSearchAgain_WhenRadarrAlreadyFollowsTheMovie()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", """[{"id":12,"tmdbId":603,"hasFile":false}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        var reference = await _radarr.SubmitAsync(Movie());

        reference.Should().Be("12");
        var command = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        command.GetProperty("name").GetString().Should().Be("MoviesSearch");
        command.GetProperty("movieIds")[0].GetInt32().Should().Be(12);
    }

    [Test]
    public async Task Radarr_Submit_ShouldSendNothing_WhenRadarrAlreadyHasTheFile()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", """[{"id":12,"tmdbId":603,"hasFile":true}]""");

        var reference = await _radarr.SubmitAsync(Movie());

        reference.Should().Be("12");
        _http.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
    }

    [Test]
    public async Task Radarr_Submit_ShouldThrowWithTheAnswerOfTheService_WhenItRefuses()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", """{"error":"Unauthorized"}""", HttpStatusCode.Unauthorized);

        var act = () => _radarr.SubmitAsync(Movie());

        (await act.Should().ThrowAsync<HttpRequestException>()).WithMessage("HTTP 401*Unauthorized*");
    }

    [Test]
    public async Task Radarr_Submit_ShouldThrow_WhenTheMovieHasNoTmdbIdentifier()
    {
        var act = () => _radarr.SubmitAsync(Movie(tmdbId: null));

        await act.Should().ThrowAsync<InvalidOperationException>();
        _http.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Radarr_Progress_ShouldReadTheDownloadQueue()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?movieId=12",
            """[{"size":1000,"sizeleft":250,"trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:30:00Z"}]""");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Percent.Should().Be(75);
        progress.EstimatedCompletion.Should().Be(new DateTimeOffset(2026, 6, 1, 13, 30, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Radarr_Progress_ShouldSaySearching_WhenNothingIsQueued()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?movieId=12", "[]");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Searching);
        progress.Percent.Should().BeNull();
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayImporting_WhenTheDownloadIsDone()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?movieId=12",
            """[{"size":1000,"sizeleft":0,"trackedDownloadState":"importPending"}]""");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Importing);
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayImported_WhenRadarrHasTheFile()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":true}""");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Imported);
        progress.Percent.Should().Be(100);
    }

    [Test]
    public async Task Radarr_Progress_ShouldBeNull_WhenRadarrNoLongerKnowsTheMovie()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", "", HttpStatusCode.NotFound);

        (await _radarr.GetProgressAsync("12")).Should().BeNull();
    }

    [Test]
    public async Task Sonarr_Submit_ShouldAddTheWholeSeriesByItsTvdbIdentifier()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/series/lookup?term=tvdb:371980", """[{"title":"Severance","tvdbId":371980,"seasons":[{"seasonNumber":1}]}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/series", """{"id":7}""", HttpStatusCode.Created);

        var reference = await _sonarr.SubmitAsync(Serie());

        reference.Should().Be("7");
        var post = _http.Requests.Single(r => r.Method == HttpMethod.Post);
        post.ApiKey.Should().Be("sonarr-key");
        post.Url.Should().Be("http://sonarr:8989/api/v3/series", "a trailing slash in the address is not doubled");
        var body = JsonDocument.Parse(post.Body!).RootElement;
        body.GetProperty("tvdbId").GetInt32().Should().Be(371980);
        body.GetProperty("seasons").GetArrayLength().Should().Be(1);
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(6);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/tv");
        body.GetProperty("monitored").GetBoolean().Should().BeTrue();
        body.GetProperty("seasonFolder").GetBoolean().Should().BeTrue();
        body.GetProperty("languageProfileId").GetInt32().Should().Be(1);
        body.GetProperty("addOptions").GetProperty("monitor").GetString().Should().Be("all");
        body.GetProperty("addOptions").GetProperty("searchForMissingEpisodes").GetBoolean().Should().BeTrue();
    }

    [Test]
    public async Task Sonarr_Submit_ShouldSearchAgain_WhenSonarrAlreadyFollowsTheSeries()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", """[{"id":7,"tvdbId":371980}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        var reference = await _sonarr.SubmitAsync(Serie());

        reference.Should().Be("7");
        var command = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        command.GetProperty("name").GetString().Should().Be("SeriesSearch");
        command.GetProperty("seriesId").GetInt32().Should().Be(7);
    }

    [Test]
    public async Task Sonarr_Submit_ShouldThrow_WhenTheSeriesHasNoTvdbIdentifier()
    {
        var act = () => _sonarr.SubmitAsync(Serie(tvdbId: null));

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*TVDB*");
        _http.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Sonarr_Submit_ShouldThrow_WhenSonarrDoesNotKnowTheSeries()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/series/lookup?term=tvdb:371980", "[]");

        var act = () => _sonarr.SubmitAsync(Serie());

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Test]
    public async Task Sonarr_Progress_ShouldAddUpTheEpisodesBeingDownloaded()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7", """{"id":7,"statistics":{"episodeCount":10,"episodeFileCount":2}}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?seriesId=7",
            """
            [{"size":1000,"sizeleft":500,"trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:00:00Z"},
             {"size":1000,"sizeleft":0,"trackedDownloadState":"importing","estimatedCompletionTime":"2026-06-01T14:00:00Z"}]
            """);

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Percent.Should().Be(75);
        progress.EstimatedCompletion.Should().Be(new DateTimeOffset(2026, 6, 1, 14, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Sonarr_Progress_ShouldGiveTheShareOfEpisodes_WhenNothingIsQueued()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7", """{"id":7,"statistics":{"episodeCount":10,"episodeFileCount":4}}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?seriesId=7", "[]");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Searching);
        progress.Percent.Should().Be(40);
    }

    [Test]
    public async Task Sonarr_Progress_ShouldSayImported_WhenEveryEpisodeHasAFile()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7", """{"id":7,"statistics":{"episodeCount":10,"episodeFileCount":10}}""");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Imported);
    }

    [Test]
    public async Task ReadOptions_ShouldListProfilesAndFolders()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/system/status", """{"version":"5.14.0"}""");
        _http.Respond(HttpMethod.Get, "/api/v3/qualityprofile", """[{"id":1,"name":"Any"},{"id":4,"name":"HD-1080p"}]""");
        _http.Respond(HttpMethod.Get, "/api/v3/rootfolder", """[{"id":1,"path":"/movies"}]""");

        var result = await _api.ReadOptionsAsync(new ArrConnection("http://radarr:7878", "key"));

        result.Success.Should().BeTrue();
        result.Version.Should().Be("5.14.0");
        result.QualityProfiles.Select(p => (p.Id, p.Name)).Should().Equal((1, "Any"), (4, "HD-1080p"));
        result.RootFolders.Should().Equal("/movies");
    }

    [Test]
    public async Task ReadOptions_ShouldReturnTheError_WhenTheKeyIsRefused()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/system/status", "", HttpStatusCode.Unauthorized);

        var result = await _api.ReadOptionsAsync(new ArrConnection("http://radarr:7878", "bad"));

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("401");
    }

    [TestCase("", "key")]
    [TestCase("http://radarr", "")]
    [TestCase("ftp://radarr", "key")]
    [TestCase("radarr:7878", "key")]
    public async Task ReadOptions_ShouldNotCallAnything_WhenTheAddressOrTheKeyIsUnusable(string baseUrl, string apiKey)
    {
        var result = await _api.ReadOptionsAsync(new ArrConnection(baseUrl, apiKey));

        result.Success.Should().BeFalse();
        _http.Requests.Should().BeEmpty();
    }

    [Test]
    public void ImportPayload_ShouldReadTheFileOfARadarrImport()
    {
        var body = JsonDocument.Parse("""{"eventType":"Download","movie":{"folderPath":"/movies/Dune (2021)"},"movieFile":{"path":"/movies/Dune (2021)/Dune.mkv"}}""").RootElement;

        ArrImportPayload.ReadImportedPaths(body).Should().Equal("/movies/Dune (2021)/Dune.mkv");
    }

    [Test]
    public void ImportPayload_ShouldReadEveryFileOfASonarrImport()
    {
        var body = JsonDocument.Parse("""{"eventType":"Download","series":{"path":"/tv/Severance"},"episodeFiles":[{"path":"/tv/Severance/S01E01.mkv"},{"path":"/tv/Severance/S01E02.mkv"}]}""").RootElement;

        ArrImportPayload.ReadImportedPaths(body).Should().Equal("/tv/Severance/S01E01.mkv", "/tv/Severance/S01E02.mkv");
    }

    [Test]
    public void ImportPayload_ShouldFallBackToTheFolderOfTheTitle()
    {
        var body = JsonDocument.Parse("""{"eventType":"Download","series":{"path":"/tv/Severance"}}""").RootElement;

        ArrImportPayload.ReadImportedPaths(body).Should().Equal("/tv/Severance");
    }

    [TestCase("""{"eventType":"Test","movie":{"folderPath":"/movies/x"}}""")]
    [TestCase("""{"eventType":"Grab","movieFile":{"path":"/movies/x.mkv"}}""")]
    [TestCase("""{"movieFile":{"path":"/movies/x.mkv"}}""")]
    [TestCase("[]")]
    public void ImportPayload_ShouldIgnoreEverythingButAnImport(string json)
    {
        ArrImportPayload.ReadImportedPaths(JsonDocument.Parse(json).RootElement).Should().BeEmpty();
    }

    [Test]
    public async Task NotifyImported_ShouldQueueOneScanPerLibraryThatHoldsAPath()
    {
        using var bed = new DiscoveryTestBed();
        var library = await bed.Context.Libraries.FindAsync(bed.Catalog.LibraryId);
        library!.RootPath = "/media/movies";
        await bed.SaveAsync();
        var sender = Substitute.For<ISender>();
        var handler = new NotifyMediaImportedCommandHandler(bed.Context, sender);

        var queued = await handler.Handle(
            new NotifyMediaImportedCommand(["/media/movies/Dune/Dune.mkv", "/media/movies2/Other.mkv", "/elsewhere/x.mkv", " "]),
            CancellationToken.None);

        queued.Should().Be(1);
        await sender.Received(1).Send(
            Arg.Is<CreateBackgroundTaskCommand>(c =>
                c.TargetEntityId == library.Id
                && c.Lane == BackgroundTaskLane.LibraryScan
                && ((IndexLibraryPathsCommand)c.Request).Paths.SequenceEqual(new[] { "/media/movies/Dune/Dune.mkv" })),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task NotifyImported_ShouldQueueNothing_WhenNoLibraryHoldsThePath()
    {
        using var bed = new DiscoveryTestBed();
        var sender = Substitute.For<ISender>();
        var handler = new NotifyMediaImportedCommandHandler(bed.Context, sender);

        var queued = await handler.Handle(new NotifyMediaImportedCommand(["/elsewhere/x.mkv"]), CancellationToken.None);

        queued.Should().Be(0);
        await sender.DidNotReceive().Send(Arg.Any<CreateBackgroundTaskCommand>(), Arg.Any<CancellationToken>());
    }

    private sealed record RecordedRequest(HttpMethod Method, string Url, string? ApiKey, string? Body);

    /// <summary>Answers by method and path, and remembers what was sent.</summary>
    private sealed class ArrStubHandler : HttpMessageHandler
    {
        private readonly Dictionary<(HttpMethod, string), (HttpStatusCode Status, string Body)> _responses = [];

        public List<RecordedRequest> Requests { get; } = [];

        public void Respond(HttpMethod method, string pathAndQuery, string body, HttpStatusCode status = HttpStatusCode.OK) =>
            _responses[(method, pathAndQuery)] = (status, body);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("X-Api-Key", out var keys);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.ToString(), keys?.FirstOrDefault(), body));

            if (!_responses.TryGetValue((request.Method, request.RequestUri.PathAndQuery), out var response))
                throw new InvalidOperationException($"No answer set for {request.Method} {request.RequestUri.PathAndQuery}");

            return new HttpResponseMessage(response.Status)
            {
                Content = new StringContent(response.Body, Encoding.UTF8, "application/json")
            };
        }
    }
}
