using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Titles a media service already watches for, shown as requested without a request of K7.</summary>
[TestFixture]
public class MediaServiceLibraryTests
{
    private const string RadarrKey = "radarr|http://radarr:7878";

    private DiscoveryTestBed _bed = null!;
    private GetExternalTitleQueryHandler _title = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _title = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context,
            _bed.CurrentUser,
            _bed.Access,
            _bed.ExternalCatalog,
            _bed.States,
            _bed.Quota,
            _bed.Policy,
            _bed.Seasons,
            _bed.SerieFollows,
            _bed.Processor,
            _bed.Gate,
            _bed.Submissions,
            new MediaRequestEventPublisher(_bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance),
            _bed.Destinations,
            _bed.SettingsService,
            _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Title_ShouldReadAsRequested_WhenRadarrWatchesForIt_WithoutARequestOrAQuotaUnit()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1 };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);

        var title = await _title.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.InService.Should().BeTrue();
        title.RequestStatus.Should().Be(MediaRequestStatus.Approved);
        title.Request.Should().BeNull();
        title.CanRequest.Should().BeFalse("the state replaces the button, like an open request");
        title.QuotaRemaining.Should().Be(1);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Title_ShouldBeAsBefore_WhenNoServiceWasRead()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var title = await _title.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.InService.Should().BeFalse();
        title.RequestStatus.Should().BeNull();
        title.CanRequest.Should().BeTrue();
    }

    [Test]
    public async Task Title_ShouldShowItsOwnRequest_WhenOneIsOpen()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Pending);
        await _bed.SaveAsync();
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);

        var title = await _title.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.InService.Should().BeFalse();
        title.RequestStatus.Should().Be(MediaRequestStatus.Pending);
        title.Request.Should().NotBeNull();
    }

    [Test]
    public async Task States_ShouldLeaveATitleTheCatalogHasToTheCatalog()
    {
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);
        var key = new ExternalTitleKey(MediaType.Movie, "10");

        var states = await _bed.States.ResolveAsync("tmdb", [key], _bed.UserId, null);

        states.IsWantedByService(key).Should().BeFalse();
        states.GetRequestStatus(key).Should().BeNull();
    }

    [Test]
    public async Task States_ShouldMarkTheCardsOfAGrid_FromTheListsOfEveryService()
    {
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);
        _bed.Library.Set("radarr-2|http://radarr-4k:7878", [new MediaServiceTitle(MediaType.Movie, "11")]);
        _bed.Library.Set("lidarr|http://lidarr:8686", [new MediaServiceTitle(MediaType.MusicAlbum, "48117B90-A16E-34CA-A514-19C702DF1158")]);
        ExternalTitle[] titles =
        [
            new(MediaType.Movie, "10", "Dune", 2021, null, null, null, null),
            new(MediaType.Movie, "11", "Arrival", 2016, null, null, null, null),
            new(MediaType.Movie, "12", "Sicario", 2015, null, null, null, null),
            new(MediaType.Serie, "10", "A series with the same number", 2020, null, null, null, null)
        ];

        var cards = await _bed.States.ToDtosAsync("tmdb", titles, _bed.UserId, null);
        var albums = await _bed.States.ToDtosAsync(
            DiscoveryTestBed.MusicProviderName,
            [new ExternalTitle(MediaType.MusicAlbum, "48117b90-a16e-34ca-a514-19c702df1158", "Discovery", 2001, null, null, null, null)],
            _bed.UserId,
            null);

        cards.Select(c => c.InService).Should().Equal(true, true, false, false);
        cards.Select(c => c.RequestStatus).Should().Equal(MediaRequestStatus.Approved, MediaRequestStatus.Approved, null, null);
        albums.Single().InService.Should().BeTrue();
    }

    [Test]
    public async Task States_ShouldForgetTheListOfAServiceNotReadForTooLong()
    {
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);
        _bed.Time.Advance(MediaServiceLibraryIndex.MaxAge + TimeSpan.FromMinutes(1));
        var key = new ExternalTitleKey(MediaType.Movie, "10");

        var states = await _bed.States.ResolveAsync("tmdb", [key], _bed.UserId, null);

        states.IsWantedByService(key).Should().BeFalse();
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheServiceAlreadyWatchesForTheMovie()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Library.Set(RadarrKey, [new MediaServiceTitle(MediaType.Movie, "10")]);

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyRequested);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Refresher_ShouldKeepTheLastList_WhenAServiceDoesNotAnswer_AndDropARemovedService()
    {
        var radarr = new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "k" };
        var sonarr = new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", ApiKey = "k" };
        var radarrDriver = Substitute.For<IMediaServiceDriver>();
        radarrDriver.Kind.Returns(MediaServiceKinds.Radarr);
        radarrDriver.ReadWantedAsync(Arg.Any<MediaServiceDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<MediaServiceTitle>>([new MediaServiceTitle(MediaType.Movie, "10")]));
        var sonarrDriver = Substitute.For<IMediaServiceDriver>();
        sonarrDriver.Kind.Returns(MediaServiceKinds.Sonarr);
        sonarrDriver.ReadWantedAsync(Arg.Any<MediaServiceDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<MediaServiceTitle>>([new MediaServiceTitle(MediaType.Serie, "20")]));
        var refresher = new MediaServiceLibraryRefresher(
            _bed.SettingsService, [radarrDriver, sonarrDriver], _bed.Library, NullLogger<MediaServiceLibraryRefresher>.Instance);
        _bed.Settings = _bed.Settings with { Services = [radarr, sonarr] };
        await refresher.RefreshAsync();

        radarrDriver.ReadWantedAsync(Arg.Any<MediaServiceDto>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<MediaServiceTitle>>(_ => throw new HttpRequestException("unreachable"));
        _bed.Settings = _bed.Settings with { Services = [radarr] };
        await refresher.RefreshAsync();

        var wanted = _bed.Library.FindWanted([new ExternalTitleKey(MediaType.Movie, "10"), new ExternalTitleKey(MediaType.Serie, "20")]);
        wanted.Should().BeEquivalentTo([new ExternalTitleKey(MediaType.Movie, "10")]);
    }

    [Test]
    public async Task Processor_ShouldAskForTheListsAgain_AfterAHandOver()
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("radarr");
        fulfiller.Supports(MediaType.Movie).Returns(true);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("12");
        _bed.Fulfillers.Add(fulfiller);
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);

        await _bed.Processor.SubmitAsync(request);

        using var waited = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var signalled = _bed.Library.WaitForRefreshAsync(TimeSpan.FromMinutes(1), waited.Token);
        (await Task.WhenAny(signalled, Task.Delay(TimeSpan.FromSeconds(5)))).Should().BeSameAs(signalled);
    }
}
