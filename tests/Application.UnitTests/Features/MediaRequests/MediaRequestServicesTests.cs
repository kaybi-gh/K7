using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoverySettings;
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

        var count = (await _bed.Availability.CloseArrivedAsync()).Count;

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

        var count = (await _bed.Availability.CloseArrivedAsync()).Count;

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

        await _bed.Availability.CloseArrivedAsync();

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
        second.Should().BeEquivalentTo(first);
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
        _bed.AddWish(MediaType.Movie, "10", otherUser);
        await _bed.SaveAsync();

        _bed.Context.Users.Remove((await _bed.Context.Users.FindAsync(otherUser))!);
        await _bed.SaveAsync();

        (await _bed.Context.MediaRequests.AnyAsync()).Should().BeFalse();
        (await _bed.Context.CollectionItems.AnyAsync()).Should().BeFalse();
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
    public void SettingsValidator_ShouldAcceptSeveralServicesOfOneKind()
    {
        var services = new List<MediaServiceDto> { Service(), Service("sonarr", MediaServiceKinds.Sonarr), Service("radarr-2") };

        IsValid(new DiscoverySettingsDto { Services = services }).Should().BeTrue();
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

    private UpdateDiscoverySettingsCommandHandler Handler() =>
        new(_bed.SettingsService, _bed.Context, _bed.Destinations, _bed.Library);

    [Test]
    public async Task UpdateSettings_ShouldTidyTheServices()
    {
        DiscoverySettingsDto? saved = null;
        await _bed.SettingsService.SetAsync(Arg.Do<DiscoverySettingsDto>(settings => saved = settings), Arg.Any<CancellationToken>());

        await Handler().Handle(
            new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
            {
                Services = [Service() with { Name = " ", BaseUrl = " http://radarr:7878/ ", ApiKey = " key " }]
            }),
            CancellationToken.None);

        saved!.Services.Should().ContainSingle().Which.Should().Be(
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "key", HasApiKey = true });
    }

    [Test]
    public async Task UpdateSettings_ShouldRemoveTheDestinationsOfADeletedService_AndKeepADefault()
    {
        _bed.Settings = new DiscoverySettingsDto { Services = [Service() with { ApiKey = "k" }, Service("radarr-2") with { ApiKey = "k" }] };
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr-2", isDefault: false);
        await _bed.SaveAsync();

        await Handler().Handle(
            new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto { Services = [Service("radarr-2") with { ApiKey = "", HasApiKey = true }] }),
            CancellationToken.None);

        var left = await _bed.Context.LibraryRequestDestinations.AsNoTracking().ToListAsync();
        left.Should().ContainSingle().Which.LibraryId.Should().Be(uhd.Id);
        left[0].IsDefault.Should().BeTrue("the default left with its service: the one left takes its place");
    }

    // Stands for the encryption of the server: what it protected reads "sealed:...".
    private sealed class Sealer : ISecretProtector
    {
        public string Protect(string secret) => secret.Length == 0 ? secret : $"sealed:{secret}";

        public string Unprotect(string protectedSecret) =>
            protectedSecret.StartsWith("sealed:", StringComparison.Ordinal) ? protectedSecret["sealed:".Length..] : string.Empty;
    }

    private static (DiscoverySettingsService Service, Func<string?> Stored) SettingsStore(string? json = null)
    {
        var stored = json;
        var store = Substitute.For<IServerSettingsService>();
        store.GetAsync(ServerSettingKeys.Discovery, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(stored));
        store.SetAsync(ServerSettingKeys.Discovery, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            stored = call.ArgAt<string>(1);
            return Task.CompletedTask;
        });
        return (new DiscoverySettingsService(store, new Sealer()), () => stored);
    }

    [Test]
    public async Task Settings_ShouldTurnDiscoverOff_WhenTheServerNeverSavedThem()
    {
        var (service, _) = SettingsStore();

        var read = await service.GetAsync();

        read.DiscoverEnabled.Should().BeFalse("a new server starts with Discover off, like requests and problem reports");
        read.RequestsEnabled.Should().BeFalse();
        read.IssuesEnabled.Should().BeFalse();
    }

    [Test]
    public async Task Settings_ShouldKeepDiscoverOn_WhenTheServerSavedItOn()
    {
        var (service, _) = SettingsStore("""{ "discoverEnabled": true, "requestsEnabled": false }""");

        var read = await service.GetAsync();

        read.DiscoverEnabled.Should().BeTrue();
    }

    [Test]
    public async Task Settings_ShouldWriteDiscoverEvenWhenItIsOff()
    {
        var (service, stored) = SettingsStore();

        await service.SetAsync(new DiscoverySettingsDto());

        // Written out, a saved choice never follows a later change of the default.
        stored().Should().Contain("\"discoverEnabled\":false");
    }

    [Test]
    public async Task Settings_ShouldKeepTheKeysOfTheServicesEncrypted_AndReadThemBack()
    {
        var (service, stored) = SettingsStore();

        await service.SetAsync(new DiscoverySettingsDto { Services = [Service() with { ApiKey = "movie-key" }] });
        var read = await service.GetAsync();

        stored().Should().Contain("sealed:movie-key").And.NotContain("\"movie-key\"");
        read.Services.Should().ContainSingle().Which.ApiKey.Should().Be("movie-key");
        read.Services[0].HasApiKey.Should().BeTrue();
    }

    [Test]
    public async Task Settings_ShouldDropAKeyThatWasNotEncrypted()
    {
        var (service, _) = SettingsStore("""
            { "services": [{ "id": "radarr", "kind": "radarr", "name": "Radarr", "baseUrl": "http://radarr:7878", "apiKey": "plain" }] }
            """);

        var read = await service.GetAsync();

        read.Services.Should().ContainSingle().Which.HasApiKey.Should().BeFalse("only a key the server encrypted is read back");
    }

    [Test]
    public async Task GetSettings_ShouldNeverSendAKey()
    {
        _bed.Settings = new DiscoverySettingsDto
        {
            Services = [Service() with { ApiKey = "movie-key" }, Service() with { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, ApiKey = "" }]
        };

        var sent = await new GetDiscoverySettingsQueryHandler(_bed.SettingsService).Handle(new GetDiscoverySettingsQuery(), CancellationToken.None);

        sent.Services.Should().OnlyContain(service => service.ApiKey == string.Empty);
        sent.Services.Select(service => service.HasApiKey).Should().Equal(true, false);
    }

    [Test]
    public async Task UpdateSettings_ShouldKeepTheKeyOfAService_WhenItComesBackWithoutOne()
    {
        _bed.Settings = new DiscoverySettingsDto { Services = [Service() with { ApiKey = "movie-key" }] };
        DiscoverySettingsDto? saved = null;
        await _bed.SettingsService.SetAsync(Arg.Do<DiscoverySettingsDto>(settings => saved = settings), Arg.Any<CancellationToken>());
        var handler = Handler();

        await handler.Handle(
            new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
            {
                MovieQuotaLimit = 2,
                Services = [Service() with { Name = "Films", ApiKey = "", HasApiKey = true }]
            }),
            CancellationToken.None);

        saved!.MovieQuotaLimit.Should().Be(2);
        saved.Services.Should().ContainSingle().Which.ApiKey.Should().Be("movie-key");
        saved.Services[0].Name.Should().Be("Films");
    }

    [Test]
    public async Task UpdateSettings_ShouldAskForTheKeyAgain_WhenTheAddressOfTheServiceChanged()
    {
        _bed.Settings = new DiscoverySettingsDto { Services = [Service() with { ApiKey = "movie-key" }] };
        var handler = Handler();

        var act = () => handler.Handle(
            new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
            {
                Services = [Service() with { BaseUrl = "http://elsewhere:7878", ApiKey = "", HasApiKey = true }]
            }),
            CancellationToken.None);

        var refused = await act.Should().ThrowAsync<K7.Server.Application.Common.Exceptions.ValidationException>();
        refused.Which.Errors.Should().ContainKey("Settings.Services[0].ApiKey");
        await _bed.SettingsService.DidNotReceive().SetAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void WithKeptKey_ShouldNotGiveTheKeyOfAServiceToAnotherAddress()
    {
        var kept = new[] { Service() with { ApiKey = "movie-key" } };

        DiscoverySettingsService.WithKeptKey(Service() with { ApiKey = "" }, kept).ApiKey.Should().Be("movie-key");
        DiscoverySettingsService.WithKeptKey(Service() with { ApiKey = "", BaseUrl = Service().BaseUrl + "/" }, kept).ApiKey.Should().Be("movie-key");
        DiscoverySettingsService.WithKeptKey(Service() with { ApiKey = "", BaseUrl = "http://attacker.test" }, kept).ApiKey.Should().BeEmpty();
        DiscoverySettingsService.WithKeptKey(Service() with { Id = "other", ApiKey = "" }, kept).ApiKey.Should().BeEmpty();
        DiscoverySettingsService.WithKeptKey(Service() with { ApiKey = "typed" }, kept).ApiKey.Should().Be("typed");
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

    [Test]
    public async Task Quota_ShouldCountArtistsApartFromAlbums()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = true, MusicQuotaLimit = 2, ArtistQuotaLimit = 1 };
        _bed.AddRequest(MediaType.MusicArtist, "056e4f3e-d505-4dad-8ec1-d04f521cbb56");
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.MusicArtist, access)).Should().Be(0);
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.MusicAlbum, access)).Should().Be(2);
    }

    [Test]
    public async Task Access_ShouldFollowTheSwitchOfEachKindOfTitle()
    {
        _bed.Settings = new DiscoverySettingsDto
        {
            RequestsEnabled = true,
            DiscoverEnabled = true,
            SerieRequestsEnabled = false,
            MusicDiscoverEnabled = false
        };

        var access = await _bed.Access.GetAsync();

        access.CanRequest(MediaType.Movie).Should().BeTrue();
        access.CanRequest(MediaType.Serie).Should().BeFalse();
        access.CanRequest(MediaType.MusicArtist).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
    }

    [Test]
    public async Task Access_ShouldBeOff_WhenEveryKindOfTitleIsSwitchedOff()
    {
        _bed.Settings = new DiscoverySettingsDto
        {
            RequestsEnabled = true,
            MovieRequestsEnabled = false,
            SerieRequestsEnabled = false,
            MusicRequestsEnabled = false
        };

        (await _bed.Access.GetAsync()).Requests.Should().BeFalse();
    }

    [Test]
    public async Task Availability_ShouldCloseTheRequestsOfTheTitleJustRead_AndLeaveTheOthersForTheEndOfTheScan()
    {
        var read = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        var other = _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Approved);
        var readId = _bed.AddCatalogMovie("Dune", "10");
        _bed.AddCatalogMovie("Arrival", "11");
        await _bed.SaveAsync();
        var media = await _bed.Context.Medias.Include(m => m.ExternalIds).SingleAsync(m => m.Id == readId);

        var closed = await _bed.Availability.CloseArrivedAsync(media);

        closed.Should().ContainSingle().Which.Should().BeSameAs(read);
        other.Status.Should().Be(MediaRequestStatus.Approved, "the end of the scan looks at every request once");
    }

    [Test]
    public async Task Availability_ShouldCloseNothing_ForATitleWithoutIdentifier()
    {
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        var mediaId = _bed.Catalog.AddMovie("Unknown");
        await _bed.SaveAsync();
        var media = await _bed.Context.Medias.Include(m => m.ExternalIds).SingleAsync(m => m.Id == mediaId);

        (await _bed.Availability.CloseArrivedAsync(media)).Should().BeEmpty();
    }
}
