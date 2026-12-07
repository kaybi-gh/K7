using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestServicesTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Availability_ShouldCloseTheRequestsWhoseTitleReachedTheCatalog()
    {
        var requester = _bed.Catalog.AddOtherUser();
        var arrived = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, requester);
        var failedButArrived = _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Failed);
        failedButArrived.FailureReason = "refused";
        var waiting = _bed.AddRequest(MediaType.Movie, "12", MediaRequestStatus.Approved);
        var declined = _bed.AddRequest(MediaType.Movie, "13", MediaRequestStatus.Declined);
        _bed.AddCatalogMovie("Dune", "10");
        _bed.AddCatalogMovie("Arrival", "11");
        _bed.AddCatalogMovie("Refused", "13");
        await _bed.SaveAsync();

        var count = await _bed.Availability.SyncAsync();

        count.Should().Be(2);
        arrived.Status.Should().Be(MediaRequestStatus.Available);
        arrived.AvailableAt.Should().Be(_bed.Time.GetUtcNow());
        failedButArrived.Status.Should().Be(MediaRequestStatus.Available);
        failedButArrived.FailureReason.Should().BeNull();
        waiting.Status.Should().Be(MediaRequestStatus.Approved);
        declined.Status.Should().Be(MediaRequestStatus.Declined);
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{requester}", MediaType.Movie, "10", MediaRequestStatus.Available, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Availability_ShouldNotCloseAShowRequest_WhenTheCatalogHasAMovieWithTheSameNumber()
    {
        var request = _bed.AddRequest(MediaType.Serie, "10", MediaRequestStatus.Approved);
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var count = await _bed.Availability.SyncAsync();

        count.Should().Be(0);
        request.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Availability_ShouldNotCountATitleWithoutPlayableFile()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        var mediaId = _bed.Catalog.AddMovie("Dune", playable: false);
        _bed.Catalog.AddExternalId(mediaId, "tmdb", "10");
        await _bed.SaveAsync();

        await _bed.Availability.SyncAsync();

        request.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Progress_ShouldAskTheServiceThatTookTheRequest_AndKeepTheAnswerAShortTime()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        request.FulfillerName = "radarr";
        request.FulfillerReference = "42";
        var sonarr = Substitute.For<IMediaRequestFulfiller>();
        sonarr.Name.Returns("sonarr");
        var radarr = Substitute.For<IMediaRequestFulfiller>();
        radarr.Name.Returns("radarr");
        radarr.GetProgressAsync("42", Arg.Any<CancellationToken>())
            .Returns(new FulfillmentProgress(MediaRequestProgressStates.Downloading, 150, null));
        _bed.Fulfillers.AddRange([sonarr, radarr]);

        var first = await _bed.Progress.GetAsync(request);
        var second = await _bed.Progress.GetAsync(request);

        first!.State.Should().Be(MediaRequestProgressStates.Downloading);
        first.Percent.Should().Be(100, "a figure out of range is brought back into it");
        second.Should().BeSameAs(first);
        await radarr.Received(1).GetProgressAsync("42", Arg.Any<CancellationToken>());
        await sonarr.DidNotReceive().GetProgressAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [TestCase(MediaRequestStatus.Pending)]
    [TestCase(MediaRequestStatus.Available)]
    [TestCase(MediaRequestStatus.Failed)]
    public async Task Progress_ShouldBeNull_WhenTheRequestIsNotOnItsWay(MediaRequestStatus status)
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", status);
        request.FulfillerName = "radarr";
        request.FulfillerReference = "42";

        (await _bed.Progress.GetAsync(request)).Should().BeNull();
    }

    [Test]
    public async Task Progress_ShouldBeNull_WhenTheServiceFails()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        request.FulfillerName = "radarr";
        request.FulfillerReference = "42";
        var radarr = Substitute.For<IMediaRequestFulfiller>();
        radarr.Name.Returns("radarr");
        radarr.GetProgressAsync("42", Arg.Any<CancellationToken>())
            .Returns<Task<FulfillmentProgress?>>(_ => throw new HttpRequestException("down"));
        _bed.Fulfillers.Add(radarr);

        (await _bed.Progress.GetAsync(request)).Should().BeNull();
    }

    [Test]
    public async Task Requests_ShouldGoWithTheirUser()
    {
        var otherUser = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "10", userId: otherUser);
        _bed.AddWatchlistItem(MediaType.Movie, "10", otherUser);
        await _bed.SaveAsync();

        _bed.Context.Users.Remove((await _bed.Context.Users.FindAsync(otherUser))!);
        await _bed.SaveAsync();

        (await _bed.Context.MediaRequests.AnyAsync()).Should().BeFalse();
        (await _bed.Context.WatchlistItems.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public void SettingsValidator_ShouldAcceptTheDefaults()
    {
        var result = new UpdateDiscoverySettingsCommandValidator()
            .Validate(new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto()));

        result.IsValid.Should().BeTrue();
    }

    private static MediaServiceDto Service(string id = "radarr", string kind = MediaServiceKinds.Radarr) =>
        new() { Id = id, Kind = kind, Name = "Main", BaseUrl = "http://radarr:7878", ApiKey = "key" };

    private static bool IsValid(DiscoverySettingsDto settings) =>
        new UpdateDiscoverySettingsCommandValidator().Validate(new UpdateDiscoverySettingsCommand(settings)).IsValid;

    [Test]
    public void SettingsValidator_ShouldAcceptServices_WithOrWithoutAKindOfTitleSentToThem()
    {
        var services = new List<MediaServiceDto> { Service(), Service("sonarr", MediaServiceKinds.Sonarr), Service("radarr-2") };

        IsValid(new DiscoverySettingsDto { Services = services }).Should().BeTrue();
        IsValid(new DiscoverySettingsDto
        {
            Services = services,
            MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr-2", QualityProfileId = 1, RootFolderPath = "/movies" },
            SerieRoute = new MediaServiceRouteDto { ServiceId = "sonarr", QualityProfileId = 2, RootFolderPath = "/tv" }
        }).Should().BeTrue();
    }

    [TestCase("ftp://radarr", "key")]
    [TestCase("not a url", "key")]
    [TestCase("", "key")]
    [TestCase("http://radarr:7878", " ")]
    public void SettingsValidator_ShouldRefuseAServiceWithoutAnHttpAddressOrAKey(string baseUrl, string apiKey)
    {
        var settings = new DiscoverySettingsDto { Services = [Service() with { BaseUrl = baseUrl, ApiKey = apiKey }] };

        IsValid(settings).Should().BeFalse();
    }

    [TestCase("", MediaServiceKinds.Radarr)]
    [TestCase("Radarr 4K", MediaServiceKinds.Radarr)]
    [TestCase("radarr", "holyarrs")]
    public void SettingsValidator_ShouldRefuseAServiceWithABadIdOrAnUnknownKind(string id, string kind)
    {
        IsValid(new DiscoverySettingsDto { Services = [Service(id, kind)] }).Should().BeFalse();
    }

    [Test]
    public void SettingsValidator_ShouldRefuseTwoServicesWithTheSameId_OrTooMany()
    {
        IsValid(new DiscoverySettingsDto { Services = [Service(), Service()] }).Should().BeFalse();
        IsValid(new DiscoverySettingsDto
        {
            Services = [.. Enumerable.Range(1, UpdateDiscoverySettingsCommandValidator.MaxServices + 1).Select(i => Service($"radarr-{i}"))]
        }).Should().BeFalse();
    }

    [Test]
    public void SettingsValidator_ShouldRefuseAKindOfTitleSentToAServiceThatCannotTakeIt()
    {
        var complete = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 1, RootFolderPath = "/media" };

        IsValid(new DiscoverySettingsDto { Services = [Service()], SerieRoute = complete }).Should().BeFalse("Radarr does not fetch series");
        IsValid(new DiscoverySettingsDto { MovieRoute = complete }).Should().BeFalse("no such service");
        IsValid(new DiscoverySettingsDto { Services = [Service()], MovieRoute = complete with { QualityProfileId = 0 } }).Should().BeFalse();
        IsValid(new DiscoverySettingsDto { Services = [Service()], MovieRoute = complete with { RootFolderPath = " " } }).Should().BeFalse();
        IsValid(new DiscoverySettingsDto { Services = [Service()], MovieRoute = complete }).Should().BeTrue();
    }

    [Test]
    public async Task UpdateSettings_ShouldTidyServicesAndForgetWhatARouteWithoutServiceHeld()
    {
        DiscoverySettingsDto? saved = null;
        await _bed.SettingsService.SetAsync(Arg.Do<DiscoverySettingsDto>(settings => saved = settings), Arg.Any<CancellationToken>());
        var handler = new UpdateDiscoverySettingsCommandHandler(_bed.SettingsService);

        await handler.Handle(
            new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
            {
                Services = [Service() with { Name = " ", BaseUrl = " http://radarr:7878/ ", ApiKey = " key " }],
                MovieRoute = new MediaServiceRouteDto { ServiceId = " radarr ", QualityProfileId = 4, RootFolderPath = " /movies " },
                SerieRoute = new MediaServiceRouteDto { QualityProfileId = 6, RootFolderPath = "/tv" }
            }),
            CancellationToken.None);

        saved!.Services.Should().ContainSingle().Which.Should().Be(
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "key" });
        saved.MovieRoute.Should().Be(new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/movies" });
        saved.SerieRoute.Should().Be(new MediaServiceRouteDto());
    }

    private static async Task<DiscoverySettingsDto> ReadSavedAsync(string json)
    {
        var store = Substitute.For<IServerSettingsService>();
        store.GetAsync(ServerSettingKeys.Discovery, Arg.Any<CancellationToken>()).Returns(json);
        return await new DiscoverySettingsService(store).GetAsync();
    }

    [Test]
    public async Task Settings_ShouldTurnTheFormerRadarrAndSonarrBlocksIntoServices()
    {
        var settings = await ReadSavedAsync("""
            {
              "requestsEnabled": true,
              "movieQuotaLimit": 3,
              "radarr": { "enabled": true, "baseUrl": "http://radarr:7878", "apiKey": "movie-key", "qualityProfileId": 4, "rootFolderPath": "/movies" },
              "sonarr": { "enabled": false, "baseUrl": "http://sonarr:8989", "apiKey": "serie-key", "qualityProfileId": 6, "rootFolderPath": "/tv" }
            }
            """);

        settings.RequestsEnabled.Should().BeTrue();
        settings.MovieQuotaLimit.Should().Be(3);
        settings.Services.Should().Equal(
            new MediaServiceDto { Id = "radarr", Kind = "radarr", Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "movie-key" },
            new MediaServiceDto { Id = "sonarr", Kind = "sonarr", Name = "Sonarr", BaseUrl = "http://sonarr:8989", ApiKey = "serie-key" });
        settings.MovieRoute.Should().Be(new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/movies" });
        settings.SerieRoute.ServiceId.Should().BeNull("Sonarr was switched off: it is kept, but takes nothing");
        IsValid(settings with { SerieRoute = new MediaServiceRouteDto() }).Should().BeTrue();
    }

    [Test]
    public async Task Settings_ShouldKeepNoService_WhenTheFormerBlocksWereEmpty()
    {
        var settings = await ReadSavedAsync("""{"radarr":{"enabled":false,"baseUrl":"","apiKey":""},"sonarr":{}}""");

        settings.Services.Should().BeEmpty();
        settings.MovieRoute.Should().Be(new MediaServiceRouteDto());
    }

    [Test]
    public async Task Settings_ShouldReadTheServicesAsSaved_WhenTheyAreAlreadyListed()
    {
        var settings = await ReadSavedAsync("""
            {
              "services": [{ "id": "radarr-2", "kind": "radarr", "name": "4K", "baseUrl": "http://radarr-4k", "apiKey": "key" }],
              "movieRoute": { "serviceId": "radarr-2", "qualityProfileId": 9, "rootFolderPath": "/movies-4k" },
              "radarr": { "enabled": true, "baseUrl": "http://old", "apiKey": "old" }
            }
            """);

        settings.Services.Should().ContainSingle().Which.Id.Should().Be("radarr-2");
        settings.MovieRoute.ServiceId.Should().Be("radarr-2");
    }

    [TestCase(-1, 7)]
    [TestCase(1001, 7)]
    [TestCase(5, 0)]
    [TestCase(5, 366)]
    public void SettingsValidator_ShouldRefuseAQuotaOutOfRange(int limit, int days)
    {
        var settings = new DiscoverySettingsDto { MovieQuotaLimit = limit, MovieQuotaDays = days };

        var result = new UpdateDiscoverySettingsCommandValidator().Validate(new UpdateDiscoverySettingsCommand(settings));

        result.IsValid.Should().BeFalse();
    }
}
