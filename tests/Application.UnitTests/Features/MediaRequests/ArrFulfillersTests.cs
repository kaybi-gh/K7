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
using Microsoft.EntityFrameworkCore;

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
    private DiscoveryTestBed _bed = null!;
    private Guid _films;
    private Guid _series;

    private const string ArtistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string ReleaseGroupId = "48117b90-a16e-34ca-a514-19c702df1158";

    [SetUp]
    public async Task SetUp()
    {
        _http = new ArrStubHandler();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_http, disposeHandler: false));

        _settings = Substitute.For<IDiscoverySettingsService>();
        Use(Settings());

        _bed = new DiscoveryTestBed();
        _films = _bed.AddLibrary("Films", LibraryMediaType.Movie).Id;
        _series = _bed.AddLibrary("Series", LibraryMediaType.Serie).Id;
        _bed.AddDestination(_films, LibraryMediaType.Movie, "radarr", isDefault: true, rootFolder: "/movies", qualityProfileId: 4);
        _bed.AddDestination(_series, LibraryMediaType.Serie, "sonarr", isDefault: true, rootFolder: "/tv", qualityProfileId: 6);
        await _bed.SaveAsync();

        _api = new ArrApiClient(factory);
        var snapshots = new MediaServiceSnapshotCache(TimeProvider.System);
        _source = new ConfiguredFulfillerSource(
            _settings,
            _bed.Context,
            [new RadarrFulfiller(_api, snapshots), new SonarrFulfiller(_api, snapshots), new LidarrFulfiller(_api, snapshots)]);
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
        ]
    };

    private static DiscoverySettingsDto MusicSettings() => Settings() with
    {
        Services = [Service("lidarr", MediaServiceKinds.Lidarr, "http://lidarr:8686", "lidarr-key")]
    };

    // The music library goes to Lidarr, with the metadata profile given.
    private async Task UseMusicAsync(int metadataProfileId = 2)
    {
        Use(MusicSettings());
        await _bed.Context.LibraryRequestDestinations.Where(d => d.MediaType == LibraryMediaType.Music).ExecuteDeleteAsync();
        var music = _bed.Context.Libraries.Local.FirstOrDefault(l => l.MediaType == LibraryMediaType.Music)
            ?? _bed.AddLibrary("Music", LibraryMediaType.Music);
        _bed.AddDestination(
            music.Id, LibraryMediaType.Music, "lidarr", isDefault: true, rootFolder: "/music", qualityProfileId: 3,
            metadataProfileId: metadataProfileId);
        await _bed.SaveAsync();
    }

    private static FulfillmentTarget Album() =>
        new(MediaType.MusicAlbum, "Discovery", 2001, null, null, null, ArtistId, ReleaseGroupId, "Daft Punk");

    private void Use(DiscoverySettingsDto settings) =>
        _settings.GetAsync(Arg.Any<CancellationToken>()).Returns(settings);

    [TearDown]
    public void TearDown()
    {
        _http.Dispose();
        _bed.Dispose();
    }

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
    public async Task FindFor_ShouldGiveNothing_WhenTheTypeHasNoDestinationOrItIsHalfFilled()
    {
        await _bed.Context.LibraryRequestDestinations.Where(d => d.MediaType == LibraryMediaType.Movie).ExecuteDeleteAsync();
        await _bed.Context.LibraryRequestDestinations
            .Where(d => d.MediaType == LibraryMediaType.Serie)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.QualityProfileId, 0));

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.Serie)).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldGiveNothing_WhenTheServiceIsGoneOrCannotFetchThatKind()
    {
        await _bed.Context.LibraryRequestDestinations
            .Where(d => d.MediaType == LibraryMediaType.Movie)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.ServiceId, "sonarr"));
        await _bed.Context.LibraryRequestDestinations
            .Where(d => d.MediaType == LibraryMediaType.Serie)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.ServiceId, "deleted"));

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.Serie)).Should().BeNull();
        (await _source.FindForAsync(MediaType.MusicAlbum)).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldGiveNothing_WhenNoDriverKnowsTheKindOfTheService()
    {
        Use(Settings() with { Services = [Service("holyarrs", "holyarrs", "http://holyarrs", "key")] });
        await _bed.Context.LibraryRequestDestinations
            .Where(d => d.MediaType == LibraryMediaType.Movie)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.ServiceId, "holyarrs"));

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
        (await _source.FindByNameAsync("holyarrs")).Should().BeNull();
    }

    [Test]
    public async Task FindFor_ShouldSendToTheLibraryAsked_WithItsInstanceFolderAndProfile()
    {
        var settings = Settings();
        Use(settings with
        {
            Services = [.. settings.Services, Service("radarr-2", MediaServiceKinds.Radarr, "http://radarr-4k:7878", "second-key")]
        });
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie).Id;
        _bed.AddDestination(uhd, LibraryMediaType.Movie, "radarr-2", rootFolder: "/movies-4k", qualityProfileId: 9);
        await _bed.SaveAsync();
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/movie/lookup/tmdb?tmdbId=603", """{"title":"The Matrix","tmdbId":603}""");
        _http.Respond(HttpMethod.Post, "/api/v3/movie", """{"id":12,"tmdbId":603}""", HttpStatusCode.Created);

        var fulfiller = await _source.FindForAsync(MediaType.Movie, uhd);
        await fulfiller!.SubmitAsync(Movie());

        fulfiller.Name.Should().Be("radarr-2");
        fulfiller.LibraryId.Should().Be(uhd);
        var post = _http.Requests.Single(r => r.Method == HttpMethod.Post);
        post.ApiKey.Should().Be("second-key");
        var body = JsonDocument.Parse(post.Body!).RootElement;
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(9);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/movies-4k");
    }

    [Test]
    public async Task FindFor_ShouldSendTheProfileChosen_InPlaceOfTheOneOfTheLibrary()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/movie/lookup/tmdb?tmdbId=603", """{"title":"The Matrix","tmdbId":603}""");
        _http.Respond(HttpMethod.Post, "/api/v3/movie", """{"id":12,"tmdbId":603}""", HttpStatusCode.Created);

        var fulfiller = await _source.FindForAsync(MediaType.Movie, _films, qualityProfileId: 7);
        await fulfiller!.SubmitAsync(Movie());

        var body = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(7);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/movies");
    }

    [Test]
    public async Task FindFor_ShouldGiveNoService_WhenTheLibraryAskedHasNoDestination()
    {
        var gone = Guid.NewGuid();

        (await _source.FindForAsync(MediaType.Movie, gone, qualityProfileId: 7)).Should().BeNull("the request waits for an administrator, never sent to the default library");
        (await _source.FindForAsync(MediaType.Movie))!.LibraryId.Should().Be(_films, "a request made without a library still goes to the default one");
    }

    [Test]
    public async Task FindByName_ShouldStillReachAService_WhenNoLibraryGoesToIt()
    {
        await _bed.Context.LibraryRequestDestinations.ExecuteDeleteAsync();
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":true}""");

        var fulfiller = await _source.FindByNameAsync("radarr");
        var progress = await fulfiller!.GetProgressAsync("12");

        (await _source.FindForAsync(MediaType.Movie)).Should().BeNull();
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
    public async Task Radarr_Submit_ShouldMonitorAgain_AMovieRadarrKnowsButLeftAside()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", """[{"id":12,"tmdbId":603,"hasFile":false,"monitored":false,"title":"The Matrix"}]""");
        _http.Respond(HttpMethod.Put, "/api/v3/movie/12", """{"id":12}""", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        await _radarr.SubmitAsync(Movie());

        var update = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Put).Body!).RootElement;
        update.GetProperty("monitored").GetBoolean().Should().BeTrue();
        update.GetProperty("title").GetString().Should().Be("The Matrix", "the movie goes back as Radarr gave it");
    }

    [Test]
    public async Task Sonarr_Submit_ShouldMonitorAgain_ASeriesSonarrKnowsButLeftAside()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", """[{"id":7,"tvdbId":371980,"monitored":false}]""");
        _http.Respond(HttpMethod.Put, "/api/v3/series/7", """{"id":7}""", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        await _sonarr.SubmitAsync(Serie());

        _http.Requests.Where(r => r.Method == HttpMethod.Put).Should().ContainSingle()
            .Which.Body.Should().Contain("\"monitored\":true");
    }

    [Test]
    public async Task Submit_ShouldSayTheAddressIsNotTheApi_WhenAWebPageAnswers()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie?tmdbId=603", "<html>Not found</html>", HttpStatusCode.NotFound, "text/html");

        var act = () => _radarr.SubmitAsync(Movie());

        (await act.Should().ThrowAsync<HttpRequestException>("a 404 page is not 'Radarr does not know this movie'"))
            .Which.Message.Should().Contain("URL base");
    }

    [Test]
    public async Task ReadOptions_ShouldSayTheAddressIsNotTheApi_WhenTheServiceAnswersItsWebPage()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/system/status", "<html>Radarr</html>", HttpStatusCode.OK, "text/html");

        var result = await _api.ReadOptionsAsync(new ArrConnection("http://radarr:7878", "radarr-key"));

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("URL base");
    }

    [Test]
    public async Task ReadOptions_ShouldNotFollowARedirection_AndSayWhereItPoints()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/system/status", "", HttpStatusCode.Redirect, location: "https://elsewhere.example/login");

        var result = await _api.ReadOptionsAsync(new ArrConnection("http://radarr:7878", "radarr-key"));

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("https://elsewhere.example/login");
        _http.Requests.Should().ContainSingle("the key is not sent to where the answer points");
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
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details",
            """
            [{"movieId":12,"size":1000,"sizeleft":250,"status":"downloading","trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:30:00Z"},
             {"movieId":13,"size":1000,"sizeleft":1000,"status":"paused","trackedDownloadState":"downloading"}]
            """);
        _http.Respond(HttpMethod.Get, "/api/v3/command", "[]");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Percent.Should().Be(75);
        progress.EstimatedCompletion.Should().Be(new DateTimeOffset(2026, 6, 1, 13, 30, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Radarr_Progress_ShouldSaySearching_WhenASearchOfTheMovieRuns()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false,"monitored":true}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """[{"name":"MoviesSearch","status":"started","body":{"movieIds":[12]}}]""");

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Searching);
        progress.Percent.Should().BeNull();
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayWaiting_WhenTheSearchEndedWithNothingQueued()
    {
        // The movie was added (or Radarr already had it) and searched: the search is over,
        // found nothing, and the movie stays monitored. It used to read "searching" forever.
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false,"monitored":true}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details", """[{"movieId":40,"size":10,"sizeleft":5}]""");
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """
            [{"name":"MoviesSearch","status":"completed","body":{"movieIds":[12]}},
             {"name":"MoviesSearch","status":"started","body":{"movieIds":[40]}},
             {"name":"RssSync","status":"started","body":{}}]
            """);

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Waiting);
        progress.Percent.Should().BeNull();
    }

    [Test]
    public async Task Radarr_Progress_ShouldStillSaySearching_WhenTheSearchJustEnded()
    {
        // A search that found a release has ended, but the release only shows in the queue once
        // Radarr has looked at its download client again: in between it is not "nothing found".
        var ended = DateTimeOffset.UtcNow.AddSeconds(-20).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false,"monitored":true}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """[{"name":"MoviesSearch","status":"completed","ended":"ENDED","body":{"movieIds":[12]}}]""".Replace("ENDED", ended, StringComparison.Ordinal));

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Searching);
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayWaiting_WhenTheSearchEndedAWhileAgo()
    {
        var ended = DateTimeOffset.UtcNow.Add(-ArrActivity.HandOverTime).AddSeconds(-30)
            .ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false,"monitored":true}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """[{"name":"MoviesSearch","status":"completed","ended":"ENDED","body":{"movieIds":[12]}}]""".Replace("ENDED", ended, StringComparison.Ordinal));

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Waiting);
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayWaiting_WhenTheServiceDoesNotListItsCommands()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command", "", HttpStatusCode.InternalServerError);

        var progress = await _radarr.GetProgressAsync("12");

        progress!.State.Should().Be(MediaRequestProgressStates.Waiting);
    }

    [Test]
    public async Task Radarr_Progress_ShouldSayImporting_WhenTheDownloadIsDone()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details",
            """[{"movieId":12,"size":1000,"sizeleft":0,"status":"completed","trackedDownloadState":"importPending"}]""");
        _http.Respond(HttpMethod.Get, "/api/v3/command", "[]");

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
        _http.Requests.Should().ContainSingle("a movie on the disk of Radarr needs no queue");
    }

    [Test]
    public async Task Radarr_Progress_ShouldReadTheQueueOnce_ForSeveralMovies()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", """{"id":12,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/movie/13", """{"id":13,"hasFile":false}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details",
            """[{"movieId":13,"size":100,"sizeleft":50,"status":"queued","trackedDownloadState":"downloading"}]""");
        _http.Respond(HttpMethod.Get, "/api/v3/command", "[]");

        var first = await _radarr.GetProgressAsync("12");
        var second = await _radarr.GetProgressAsync("13");

        first!.State.Should().Be(MediaRequestProgressStates.Waiting);
        second!.State.Should().Be(MediaRequestProgressStates.Queued);
        _http.Requests.Count(r => r.Url.EndsWith("/queue/details", StringComparison.Ordinal)).Should().Be(1);
        _http.Requests.Count(r => r.Url.EndsWith("/command", StringComparison.Ordinal)).Should().Be(1);
    }

    [TestCase("downloading", "downloading", "ok", MediaRequestProgressStates.Downloading)]
    [TestCase("queued", "downloading", "ok", MediaRequestProgressStates.Queued)]
    [TestCase("delay", null, null, MediaRequestProgressStates.Queued)]
    [TestCase("paused", "downloading", "ok", MediaRequestProgressStates.Paused)]
    [TestCase("warning", "downloading", "warning", MediaRequestProgressStates.Warning)]
    [TestCase("downloading", "downloading", "warning", MediaRequestProgressStates.Warning)]
    [TestCase("completed", "importBlocked", "warning", MediaRequestProgressStates.Warning)]
    [TestCase("failed", "failedPending", "error", MediaRequestProgressStates.Warning)]
    [TestCase("completed", "importPending", "ok", MediaRequestProgressStates.Importing)]
    [TestCase("completed", "importing", "ok", MediaRequestProgressStates.Importing)]
    [TestCase("completed", null, null, MediaRequestProgressStates.Importing)]
    public void Activity_StateOf_ShouldReadTheStateOfTheDownload(string status, string? trackedState, string? trackedStatus, string expected)
    {
        var item = new ArrQueueItem(1, null, null, "d", 100, 50, status, trackedState, trackedStatus, null);

        ArrActivity.StateOf(item).Should().Be(expected);
    }

    [Test]
    public void Activity_Summarize_ShouldCountASeasonPackOnce_AndKeepTheMostActiveState()
    {
        ArrQueueItem[] items =
        [
            new(7, 1, 101, "pack", 1000, 400, "downloading", "downloading", "ok", null),
            new(7, 1, 102, "pack", 1000, 400, "downloading", "downloading", "ok", null),
            new(7, 2, 201, "single", 1000, 1000, "paused", "downloading", "ok", null)
        ];

        var summary = ArrActivity.Summarize(items);

        summary!.Value.State.Should().Be(MediaRequestProgressStates.Downloading);
        summary.Value.Percent.Should().Be(30);
    }

    [Test]
    public async Task Radarr_Progress_ShouldBeNull_WhenRadarrNoLongerKnowsTheMovie()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/movie/12", "", HttpStatusCode.NotFound);

        (await _radarr.GetProgressAsync("12")).Should().BeNull();
    }

    [TestCase(null, "standard")]
    [TestCase("anime", "anime")]
    [TestCase("daily", "daily")]
    public async Task Sonarr_Submit_ShouldSendTheSeriesTypeOfTheLibrary_WithItsFolderAndProfile(string? seriesType, string expected)
    {
        await _bed.Context.LibraryRequestDestinations
            .Where(d => d.MediaType == LibraryMediaType.Serie)
            .ExecuteUpdateAsync(d => d
                .SetProperty(x => x.SeriesType, seriesType)
                .SetProperty(x => x.RootFolderPath, "/anime"));
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/series/lookup?term=tvdb:371980", """[{"title":"Frieren","tvdbId":371980,"seasons":[{"seasonNumber":1}]}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/series", """{"id":7}""", HttpStatusCode.Created);

        var sonarr = await _source.FindForAsync(MediaType.Serie, _series);
        await sonarr!.SubmitAsync(Serie());

        var body = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        body.GetProperty("seriesType").GetString().Should().Be(expected);
        body.GetProperty("rootFolderPath").GetString().Should().Be("/anime");
        body.GetProperty("qualityProfileId").GetInt32().Should().Be(6);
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
    public async Task Sonarr_Submit_ShouldMonitorOnlyTheAskedSeasons_WhenItAddsTheSeries()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/series/lookup?term=tvdb:371980",
            """[{"title":"Severance","tvdbId":371980,"seasons":[{"seasonNumber":0},{"seasonNumber":1},{"seasonNumber":2},{"seasonNumber":3}]}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/series", """{"id":7}""", HttpStatusCode.Created);

        await _sonarr.SubmitAsync(Serie() with { Seasons = [2, 3] });

        var body = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        var monitored = body.GetProperty("seasons").EnumerateArray()
            .ToDictionary(s => s.GetProperty("seasonNumber").GetInt32(), s => s.GetProperty("monitored").GetBoolean());
        monitored.Should().BeEquivalentTo(new Dictionary<int, bool> { [0] = false, [1] = false, [2] = true, [3] = true });
        var addOptions = body.GetProperty("addOptions");
        addOptions.TryGetProperty("monitor", out _).Should().BeFalse("Sonarr follows the flag of each season without a monitoring choice");
        addOptions.GetProperty("searchForMissingEpisodes").GetBoolean().Should().BeTrue();
    }

    [Test]
    public async Task Sonarr_Submit_ShouldMonitorAndSearchTheAskedSeasons_WhenSonarrAlreadyHasTheSeries()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980",
            """[{"id":7,"tvdbId":371980,"monitored":true,"seasons":[{"seasonNumber":1,"monitored":true},{"seasonNumber":2,"monitored":false},{"seasonNumber":3,"monitored":false}]}]""");
        _http.Respond(HttpMethod.Put, "/api/v3/series/7", """{"id":7}""", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        await _sonarr.SubmitAsync(Serie() with { Seasons = [3] });

        var update = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Put).Body!).RootElement;
        var monitored = update.GetProperty("seasons").EnumerateArray()
            .ToDictionary(s => s.GetProperty("seasonNumber").GetInt32(), s => s.GetProperty("monitored").GetBoolean());
        monitored.Should().BeEquivalentTo(
            new Dictionary<int, bool> { [1] = true, [2] = false, [3] = true },
            "a season another request asked for stays monitored, one nobody asked for stays aside");
        var command = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement;
        command.GetProperty("name").GetString().Should().Be("SeasonSearch");
        command.GetProperty("seriesId").GetInt32().Should().Be(7);
        command.GetProperty("seasonNumber").GetInt32().Should().Be(3);
    }

    [Test]
    public async Task Sonarr_Submit_ShouldOnlySearch_WhenTheAskedSeasonsAreAlreadyMonitored()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980",
            """[{"id":7,"tvdbId":371980,"monitored":true,"seasons":[{"seasonNumber":1,"monitored":true},{"seasonNumber":2,"monitored":true}]}]""");
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        await _sonarr.SubmitAsync(Serie() with { Seasons = [1, 2] });

        _http.Requests.Should().NotContain(r => r.Method == HttpMethod.Put);
        _http.Requests.Where(r => r.Method == HttpMethod.Post)
            .Select(r => JsonDocument.Parse(r.Body!).RootElement.GetProperty("seasonNumber").GetInt32())
            .Should().Equal(1, 2);
    }

    [Test]
    public async Task Sonarr_Submit_ShouldMonitorEverySeasonButTheSpecials_WhenTheWholeSeriesIsAskedOfAKnownSeries()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series?tvdbId=371980",
            """[{"id":7,"tvdbId":371980,"monitored":true,"seasons":[{"seasonNumber":0,"monitored":false},{"seasonNumber":1,"monitored":false}]}]""");
        _http.Respond(HttpMethod.Put, "/api/v3/series/7", """{"id":7}""", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v3/command", """{"id":1}""", HttpStatusCode.Created);

        await _sonarr.SubmitAsync(Serie());

        var update = JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Put).Body!).RootElement;
        update.GetProperty("seasons").EnumerateArray()
            .Select(s => s.GetProperty("monitored").GetBoolean())
            .Should().Equal(false, true);
        JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement
            .GetProperty("name").GetString().Should().Be("SeriesSearch");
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
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?includeEpisode=true",
            """
            [{"seriesId":7,"size":1000,"sizeleft":500,"trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:00:00Z"},
             {"seriesId":7,"size":1000,"sizeleft":0,"trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T14:00:00Z"},
             {"seriesId":8,"size":1000,"sizeleft":1000,"trackedDownloadState":"downloading"}]
            """);
        _http.Respond(HttpMethod.Get, "/api/v3/command", "[]");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Percent.Should().Be(75);
        progress.EstimatedCompletion.Should().Be(new DateTimeOffset(2026, 6, 1, 14, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Sonarr_Progress_ShouldGiveTheShareOfEpisodes_WhenNothingIsQueued()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7", """{"id":7,"statistics":{"episodeCount":10,"episodeFileCount":4}}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?includeEpisode=true", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command", "[]");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Waiting);
        progress.Percent.Should().Be(40);
    }

    [Test]
    public async Task Sonarr_Progress_ShouldSaySearching_WhileASeasonOfTheSeriesIsSearched()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7", """{"id":7,"statistics":{"episodeCount":10,"episodeFileCount":0}}""");
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?includeEpisode=true", "[]");
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """[{"name":"SeasonSearch","status":"queued","body":{"seriesId":7,"seasonNumber":2}}]""");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Searching);
    }

    [Test]
    public async Task Sonarr_Progress_ShouldTellEachSeason_WhatItHasAndWhatDownloads()
    {
        _http.Respond(HttpMethod.Get, "/api/v3/series/7",
            """
            {"id":7,"statistics":{"episodeCount":28,"episodeFileCount":12},
             "seasons":[
               {"seasonNumber":0,"monitored":false,"statistics":{"episodeCount":0,"episodeFileCount":0}},
               {"seasonNumber":1,"monitored":true,"statistics":{"episodeCount":10,"episodeFileCount":10}},
               {"seasonNumber":2,"monitored":true,"statistics":{"episodeCount":10,"episodeFileCount":2}},
               {"seasonNumber":3,"monitored":true,"statistics":{"episodeCount":8,"episodeFileCount":0}},
               {"seasonNumber":4,"monitored":false,"statistics":{"episodeCount":0,"episodeFileCount":0}}]}
            """);
        _http.Respond(HttpMethod.Get, "/api/v3/queue/details?includeEpisode=true",
            """
            [{"seriesId":7,"episodeId":201,"seasonNumber":2,"downloadId":"pack","size":1000,"sizeleft":500,"status":"downloading","trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:00:00Z"},
             {"seriesId":7,"episodeId":202,"episode":{"seasonNumber":2},"downloadId":"pack","size":1000,"sizeleft":500,"status":"downloading","trackedDownloadState":"downloading","estimatedCompletionTime":"2026-06-01T13:00:00Z"}]
            """);
        _http.Respond(HttpMethod.Get, "/api/v3/command",
            """[{"name":"SeasonSearch","status":"started","body":{"seriesId":7,"seasonNumber":3}}]""");

        var progress = await _sonarr.GetProgressAsync("7");

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Seasons!.Select(s => s.SeasonNumber).Should().Equal(1, 2, 3);
        progress.Seasons![0].State.Should().Be(MediaRequestProgressStates.Imported);
        progress.Seasons[1].Should().BeEquivalentTo(new
        {
            EpisodeCount = 10,
            EpisodeFileCount = 2,
            DownloadingCount = 2,
            State = MediaRequestProgressStates.Downloading,
            Percent = 30.0,
            EstimatedCompletion = new DateTimeOffset(2026, 6, 1, 13, 0, 0, TimeSpan.Zero)
        });
        progress.Seasons[2].State.Should().Be(MediaRequestProgressStates.Searching);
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

    [Test]
    public async Task Lidarr_ShouldTakeAlbumsAndArtists_OnceItsDestinationHasAMetadataProfile()
    {
        await UseMusicAsync();
        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);

        lidarr!.Name.Should().Be("lidarr");
        (await _source.FindForAsync(MediaType.MusicArtist)).Should().NotBeNull();

        await UseMusicAsync(metadataProfileId: 0);
        (await _source.FindForAsync(MediaType.MusicAlbum)).Should().BeNull("an artist cannot be added without a metadata profile");
    }

    [Test]
    public async Task Lidarr_Submit_ShouldAddTheAlbumWithItsArtist_MonitorItAloneAndSearchIt()
    {
        await UseMusicAsync();
        _http.Respond(HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", "[]");
        _http.Respond(
            HttpMethod.Get,
            $"/api/v1/album/lookup?term=lidarr:{ReleaseGroupId}",
            $$$"""[{"title":"Other","foreignAlbumId":"x"},{"title":"Discovery","foreignAlbumId":"{{{ReleaseGroupId}}}","artist":{"artistName":"Daft Punk","foreignArtistId":"{{{ArtistId}}}"}}]""");
        _http.Respond(HttpMethod.Post, "/api/v1/album", """{"id":77}""", HttpStatusCode.Created);
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        var reference = await lidarr!.SubmitAsync(Album());

        reference.Should().Be("77");
        var add = _http.Requests.Single(r => r.Method == HttpMethod.Post && r.Url.EndsWith("/api/v1/album", StringComparison.Ordinal));
        add.ApiKey.Should().Be("lidarr-key");
        var body = JsonDocument.Parse(add.Body!).RootElement;
        body.GetProperty("title").GetString().Should().Be("Discovery");
        body.GetProperty("monitored").GetBoolean().Should().BeTrue();
        var artist = body.GetProperty("artist");
        artist.GetProperty("artistName").GetString().Should().Be("Daft Punk", "fields of the lookup answer are sent back untouched");
        artist.GetProperty("qualityProfileId").GetInt32().Should().Be(3);
        artist.GetProperty("metadataProfileId").GetInt32().Should().Be(2);
        artist.GetProperty("rootFolderPath").GetString().Should().Be("/music");
        artist.GetProperty("monitorNewItems").GetString().Should().Be("none", "K7 decides what is fetched next, not Lidarr");
        artist.GetProperty("addOptions").GetProperty("albumsToMonitor")[0].GetString().Should().Be(ReleaseGroupId);
        artist.GetProperty("addOptions").GetProperty("searchForMissingAlbums").GetBoolean().Should().BeFalse();

        var search = _http.Requests.Single(r => r.Url.EndsWith("/api/v1/command", StringComparison.Ordinal));
        var command = JsonDocument.Parse(search.Body!).RootElement;
        command.GetProperty("name").GetString().Should().Be("AlbumSearch");
        command.GetProperty("albumIds")[0].GetInt32().Should().Be(77);
    }

    [Test]
    public async Task Lidarr_Submit_ShouldPointLidarrAtTheEditionOfThePage_AndStillTakeAnother()
    {
        // Left alone, Lidarr picks the edition itself, often the longest one.
        await UseMusicAsync();
        _http.Respond(HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", "[]");
        var lookup = """
            [{"title":"Discovery","foreignAlbumId":"GROUP","anyReleaseOk":false,"artist":{"artistName":"Daft Punk"},
              "releases":[{"foreignReleaseId":"deluxe","trackCount":31,"monitored":true},
                          {"foreignReleaseId":"original","trackCount":14,"monitored":false}]}]
            """.Replace("GROUP", ReleaseGroupId, StringComparison.Ordinal);
        _http.Respond(HttpMethod.Get, $"/api/v1/album/lookup?term=lidarr:{ReleaseGroupId}", lookup);
        _http.Respond(HttpMethod.Post, "/api/v1/album", """{"id":77}""", HttpStatusCode.Created);
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        await lidarr!.SubmitAsync(Album() with { MusicBrainzReleaseId = "original" });

        var add = _http.Requests.Single(r => r.Method == HttpMethod.Post && r.Url.EndsWith("/api/v1/album", StringComparison.Ordinal));
        var body = JsonDocument.Parse(add.Body!).RootElement;
        body.GetProperty("anyReleaseOk").GetBoolean().Should().BeTrue("a download of another edition is still imported");
        var releases = body.GetProperty("releases").EnumerateArray()
            .ToDictionary(r => r.GetProperty("foreignReleaseId").GetString()!, r => r.GetProperty("monitored").GetBoolean());
        releases.Should().Equal(new Dictionary<string, bool> { ["deluxe"] = false, ["original"] = true });
    }

    [Test]
    public async Task Lidarr_Submit_ShouldLeaveTheChoiceToLidarr_WhenItDoesNotListTheEdition()
    {
        await UseMusicAsync();
        _http.Respond(HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", "[]");
        var lookup = """
            [{"title":"Discovery","foreignAlbumId":"GROUP","anyReleaseOk":true,"artist":{"artistName":"Daft Punk"},
              "releases":[{"foreignReleaseId":"deluxe","monitored":true},{"foreignReleaseId":"other","monitored":false}]}]
            """.Replace("GROUP", ReleaseGroupId, StringComparison.Ordinal);
        _http.Respond(HttpMethod.Get, $"/api/v1/album/lookup?term=lidarr:{ReleaseGroupId}", lookup);
        _http.Respond(HttpMethod.Post, "/api/v1/album", """{"id":77}""", HttpStatusCode.Created);
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        await lidarr!.SubmitAsync(Album() with { MusicBrainzReleaseId = "original" });

        var add = _http.Requests.Single(r => r.Method == HttpMethod.Post && r.Url.EndsWith("/api/v1/album", StringComparison.Ordinal));
        var releases = JsonDocument.Parse(add.Body!).RootElement.GetProperty("releases");
        releases[0].GetProperty("monitored").GetBoolean().Should().BeTrue();
        releases[1].GetProperty("monitored").GetBoolean().Should().BeFalse();
    }

    [Test]
    public async Task Lidarr_Submit_ShouldMoveAnAlbumItListsToTheEdition_OnlyWhileItHasNoFile()
    {
        await UseMusicAsync();
        const string releases = """ "releases":[{"foreignReleaseId":"deluxe","monitored":true},{"foreignReleaseId":"original","monitored":false}] """;
        _http.Respond(
            HttpMethod.Get,
            $"/api/v1/album?foreignAlbumId={ReleaseGroupId}",
            """[{"id":77,"monitored":true,"anyReleaseOk":true,"statistics":{"trackFileCount":0},RELEASES}]""".Replace("RELEASES", releases, StringComparison.Ordinal));
        _http.Respond(HttpMethod.Put, "/api/v1/album/77", "{}", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        await lidarr!.SubmitAsync(Album() with { MusicBrainzReleaseId = "original" });

        var update = _http.Requests.Single(r => r.Method == HttpMethod.Put && r.Url.EndsWith("/api/v1/album/77", StringComparison.Ordinal));
        var sent = JsonDocument.Parse(update.Body!).RootElement.GetProperty("releases");
        sent[0].GetProperty("monitored").GetBoolean().Should().BeFalse();
        sent[1].GetProperty("monitored").GetBoolean().Should().BeTrue();

        _http.Requests.Clear();
        _http.Respond(
            HttpMethod.Get,
            $"/api/v1/album?foreignAlbumId={ReleaseGroupId}",
            """[{"id":77,"monitored":true,"anyReleaseOk":true,"statistics":{"trackFileCount":9},RELEASES}]""".Replace("RELEASES", releases, StringComparison.Ordinal));

        await lidarr.SubmitAsync(Album() with { MusicBrainzReleaseId = "original" });

        _http.Requests.Should().NotContain(r => r.Method == HttpMethod.Put, "an album with files keeps its edition");
    }

    [Test]
    public async Task Lidarr_Submit_ShouldMonitorAndSearchAnAlbumItAlreadyLists()
    {
        await UseMusicAsync();
        _http.Respond(
            HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", """[{"id":77,"monitored":false,"artistId":5}]""");
        _http.Respond(HttpMethod.Put, "/api/v1/album/monitor", "{}", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Get, "/api/v1/artist/5", """{"id":5,"artistName":"Daft Punk","monitored":false}""");
        _http.Respond(HttpMethod.Put, "/api/v1/artist/5", "{}", HttpStatusCode.Accepted);
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        var reference = await lidarr!.SubmitAsync(Album());

        reference.Should().Be("77");
        _http.Requests.Should().NotContain(r => r.Url.EndsWith("/api/v1/album", StringComparison.Ordinal), "the album is not added twice");
        var monitor = _http.Requests.Single(r => r.Url.EndsWith("/api/v1/album/monitor", StringComparison.Ordinal));
        JsonDocument.Parse(monitor.Body!).RootElement.GetProperty("albumIds")[0].GetInt32().Should().Be(77);
        var artist = _http.Requests.Single(r => r.Method == HttpMethod.Put && r.Url.EndsWith("/api/v1/artist/5", StringComparison.Ordinal));
        var sent = JsonDocument.Parse(artist.Body!).RootElement;
        sent.GetProperty("monitored").GetBoolean().Should().BeTrue();
        sent.GetProperty("artistName").GetString().Should().Be("Daft Punk");
        _http.Requests.Should().ContainSingle(r => r.Url.EndsWith("/api/v1/command", StringComparison.Ordinal));
    }

    [Test]
    public async Task Lidarr_Submit_ShouldLeaveAMonitoredAlbumAlone_AndOnlySearchIt()
    {
        await UseMusicAsync();
        _http.Respond(
            HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", """[{"id":77,"monitored":true,"artistId":5}]""");
        _http.Respond(HttpMethod.Get, "/api/v1/artist/5", """{"id":5,"monitored":true}""");
        _http.Respond(HttpMethod.Post, "/api/v1/command", """{"id":1}""", HttpStatusCode.Created);

        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        await lidarr!.SubmitAsync(Album());

        _http.Requests.Should().NotContain(r => r.Method == HttpMethod.Put);
    }

    [Test]
    public async Task Lidarr_Submit_ShouldRefuse_WhenLidarrDoesNotKnowTheAlbumOrTheIdentifierIsMissing()
    {
        await UseMusicAsync();
        _http.Respond(HttpMethod.Get, $"/api/v1/album?foreignAlbumId={ReleaseGroupId}", "[]");
        _http.Respond(HttpMethod.Get, $"/api/v1/album/lookup?term=lidarr:{ReleaseGroupId}", "[]");
        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);

        var unknown = () => lidarr!.SubmitAsync(Album());
        var withoutId = () => lidarr!.SubmitAsync(Album() with { MusicBrainzReleaseGroupId = null });

        await unknown.Should().ThrowAsync<InvalidOperationException>();
        await withoutId.Should().ThrowAsync<InvalidOperationException>();
        _http.Requests.Should().NotContain(r => r.Method == HttpMethod.Post);
    }

    [Test]
    public async Task Lidarr_Progress_ShouldTellAnImportedAlbumFromOneSearchedAndOneWaiting()
    {
        await UseMusicAsync();
        var lidarr = await _source.FindForAsync(MediaType.MusicAlbum);
        _http.Respond(HttpMethod.Get, "/api/v1/album/77", """{"id":77,"statistics":{"trackCount":14,"trackFileCount":14}}""");
        _http.Respond(HttpMethod.Get, "/api/v1/album/78", """{"id":78,"statistics":{"trackCount":14,"trackFileCount":3}}""");
        _http.Respond(HttpMethod.Get, "/api/v1/album/79", """{"id":79,"artistId":5,"statistics":{"trackCount":14,"trackFileCount":0}}""");
        _http.Respond(HttpMethod.Get, "/api/v1/queue/details", """[{"albumId":80,"size":10,"sizeleft":5}]""");
        _http.Respond(HttpMethod.Get, "/api/v1/command", """[{"name":"ArtistSearch","status":"started","body":{"artistId":5}}]""");

        var imported = await lidarr!.GetProgressAsync("77");
        var waiting = await lidarr.GetProgressAsync("78");
        var searching = await lidarr.GetProgressAsync("79");

        imported!.State.Should().Be(MediaRequestProgressStates.Imported);
        waiting!.State.Should().Be(MediaRequestProgressStates.Waiting);
        searching!.State.Should().Be(MediaRequestProgressStates.Searching);
    }

    [Test]
    public async Task ReadOptions_ShouldReadTheMetadataProfilesOfALidarr_OnItsOwnApiVersion()
    {
        _http.Respond(HttpMethod.Get, "/api/v1/system/status", """{"version":"2.9.6"}""");
        _http.Respond(HttpMethod.Get, "/api/v1/qualityprofile", """[{"id":3,"name":"Lossless"}]""");
        _http.Respond(HttpMethod.Get, "/api/v1/rootfolder", """[{"path":"/music"}]""");
        _http.Respond(HttpMethod.Get, "/api/v1/metadataprofile", """[{"id":2,"name":"Standard"}]""");

        var result = await _api.ReadOptionsAsync(
            new ArrConnection("http://lidarr:8686", "lidarr-key", ArrConnection.ApiVersionOf(MediaServiceKinds.Lidarr)));

        result.Success.Should().BeTrue();
        result.Version.Should().Be("2.9.6");
        result.MetadataProfiles.Select(p => p.Name).Should().Equal("Standard");
        result.RootFolders.Should().Equal("/music");
    }

    [Test]
    public void ImportPayload_ShouldReadTheTracksLidarrImported()
    {
        var json = """{"eventType":"Download","artist":{"path":"/music/Daft Punk"},"trackFiles":[{"path":"/music/Daft Punk/Discovery/01.flac"}]}""";

        ArrImportPayload.ReadImportedPaths(JsonDocument.Parse(json).RootElement)
            .Should().Contain("/music/Daft Punk/Discovery/01.flac");
    }

    [Test]
    public async Task Radarr_ReadWanted_ShouldListTheMonitoredMoviesWithoutAFile()
    {
        var radarr = new RadarrFulfiller(_api, new MediaServiceSnapshotCache(TimeProvider.System));
        _http.Respond(HttpMethod.Get, "/api/v3/movie",
            """
            [{"id":1,"tmdbId":603,"monitored":true,"hasFile":false},
             {"id":2,"tmdbId":604,"monitored":true,"hasFile":true},
             {"id":3,"tmdbId":605,"monitored":false,"hasFile":false},
             {"id":4,"tmdbId":0,"monitored":true,"hasFile":false}]
            """);

        var wanted = await radarr.ReadWantedAsync(Settings().Services[0]);

        wanted.Should().Equal(new MediaServiceTitle(MediaType.Movie, "603"));
    }

    [Test]
    public async Task Sonarr_ReadWanted_ShouldListTheMonitoredSeriesWithoutAnEpisode_ByTheirTmdbId()
    {
        var sonarr = new SonarrFulfiller(_api, new MediaServiceSnapshotCache(TimeProvider.System));
        _http.Respond(HttpMethod.Get, "/api/v3/series",
            """
            [{"id":1,"tvdbId":371980,"tmdbId":95396,"monitored":true,"statistics":{"episodeFileCount":0}},
             {"id":2,"tvdbId":81189,"tmdbId":1396,"monitored":true,"statistics":{"episodeFileCount":12}},
             {"id":3,"tvdbId":121361,"monitored":true,"statistics":{"episodeFileCount":0}},
             {"id":4,"tvdbId":1,"tmdbId":2,"monitored":false,"statistics":{"episodeFileCount":0}}]
            """);

        var wanted = await sonarr.ReadWantedAsync(Settings().Services[1]);

        wanted.Should().Equal(new MediaServiceTitle(MediaType.Serie, "95396"));
    }

    [Test]
    public async Task Lidarr_ReadWanted_ShouldListTheMonitoredAlbumsWithoutATrack_OfMonitoredArtists()
    {
        var lidarr = new LidarrFulfiller(_api, new MediaServiceSnapshotCache(TimeProvider.System));
        _http.Respond(HttpMethod.Get, "/api/v1/album",
            $$$"""
            [{"id":1,"foreignAlbumId":"{{{ReleaseGroupId}}}","monitored":true,"artist":{"monitored":true},"statistics":{"trackFileCount":0}},
             {"id":2,"foreignAlbumId":"other-1","monitored":true,"artist":{"monitored":false},"statistics":{"trackFileCount":0}},
             {"id":3,"foreignAlbumId":"other-2","monitored":true,"statistics":{"trackFileCount":5}},
             {"id":4,"foreignAlbumId":"other-3","monitored":false,"statistics":{"trackFileCount":0}}]
            """);

        var wanted = await lidarr.ReadWantedAsync(MusicSettings().Services[0]);

        wanted.Should().Equal(new MediaServiceTitle(MediaType.MusicAlbum, ReleaseGroupId));
    }

    [Test]
    public async Task ReadWanted_ShouldThrow_WhenTheServiceGivesNoList()
    {
        var radarr = new RadarrFulfiller(_api, new MediaServiceSnapshotCache(TimeProvider.System));
        _http.Respond(HttpMethod.Get, "/api/v3/movie", "<html></html>", HttpStatusCode.OK, "text/html");

        var act = () => radarr.ReadWantedAsync(Settings().Services[0]);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Test]
    public async Task SnapshotCache_ShouldShareOneReadBetweenCallers_AndReadAgainOnceItIsOld()
    {
        var time = new K7.Server.Application.UnitTests.Features.Discovery.TestTimeProvider(DateTimeOffset.UnixEpoch);
        var cache = new MediaServiceSnapshotCache(time);
        var reads = 0;
        var release = new TaskCompletionSource();
        async Task<int> ReadAsync(CancellationToken token)
        {
            Interlocked.Increment(ref reads);
            await release.Task.WaitAsync(token);
            return reads;
        }

        var first = cache.GetOrReadAsync("arr|radarr|activity", TimeSpan.FromSeconds(5), ReadAsync);
        var second = cache.GetOrReadAsync("arr|radarr|activity", TimeSpan.FromSeconds(5), ReadAsync);
        release.SetResult();
        (await Task.WhenAll(first, second)).Should().Equal(1, 1);

        (await cache.GetOrReadAsync("arr|radarr|activity", TimeSpan.FromSeconds(5), ReadAsync)).Should().Be(1);
        time.Advance(TimeSpan.FromSeconds(6));
        (await cache.GetOrReadAsync("arr|radarr|activity", TimeSpan.FromSeconds(5), ReadAsync)).Should().Be(2);
    }

    private sealed record RecordedRequest(HttpMethod Method, string Url, string? ApiKey, string? Body);

    /// <summary>Answers by method and path, and remembers what was sent.</summary>
    private sealed class ArrStubHandler : HttpMessageHandler
    {
        private readonly Dictionary<(HttpMethod, string), (HttpStatusCode Status, string Body, string ContentType, string? Location)> _responses = [];

        public List<RecordedRequest> Requests { get; } = [];

        public void Respond(
            HttpMethod method,
            string pathAndQuery,
            string body,
            HttpStatusCode status = HttpStatusCode.OK,
            string contentType = "application/json",
            string? location = null) =>
            _responses[(method, pathAndQuery)] = (status, body, contentType, location);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("X-Api-Key", out var keys);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.ToString(), keys?.FirstOrDefault(), body));

            if (!_responses.TryGetValue((request.Method, request.RequestUri.PathAndQuery), out var response))
                throw new InvalidOperationException($"No answer set for {request.Method} {request.RequestUri.PathAndQuery}");

            var answer = new HttpResponseMessage(response.Status)
            {
                Content = new StringContent(response.Body, Encoding.UTF8, response.ContentType)
            };
            if (response.Location is not null)
                answer.Headers.Location = new Uri(response.Location);

            return answer;
        }
    }
}
