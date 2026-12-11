using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Where a request is sent: the library chosen when it was made, inherited by what it brings.</summary>
[TestFixture]
public class RequestDestinationSendingTests
{
    private DiscoveryTestBed _bed = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons,
            _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Create_ShouldKeepTheDefaultLibraryAndItsProfile_WhenTheRequesterHadNoChoice()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true, qualityProfileId: 4, qualityProfileName: "HD-1080p");
        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr-2", qualityProfileId: 9, qualityProfileName: "UHD");
        await _bed.SaveAsync();
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");

        await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "603"), CancellationToken.None);

        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.DestinationLibraryId.Should().Be(films.Id);
        request.QualityProfileId.Should().Be(4);
        request.QualityProfileName.Should().Be("HD-1080p");
    }

    [Test]
    public async Task Create_ShouldKeepNoDestination_WhenNoLibraryOfTheTypeHasOne()
    {
        var series = _bed.AddLibrary("Series", LibraryMediaType.Serie);
        _bed.AddDestination(series.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        await _bed.SaveAsync();
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");

        await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "603"), CancellationToken.None);

        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.DestinationLibraryId.Should().BeNull();
        request.QualityProfileId.Should().BeNull();
    }

    [Test]
    public async Task Submit_ShouldAskTheServiceOfTheLibraryOfTheRequest_WithItsProfile()
    {
        var source = Substitute.For<IMediaRequestFulfillerSource>();
        var processor = ProcessorWith(source);
        var libraryId = Guid.NewGuid();
        var fulfiller = Fulfiller("radarr-2", libraryId);
        source.FindForAsync(MediaType.Movie, libraryId, 9, Arg.Any<CancellationToken>()).Returns(fulfiller);
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        var request = _bed.AddRequest(MediaType.Movie, "603", MediaRequestStatus.Approved);
        request.DestinationLibraryId = libraryId;
        request.QualityProfileId = 9;
        request.QualityProfileName = "UHD";

        (await processor.SubmitAsync(request)).Should().BeTrue();

        request.FulfillerName.Should().Be("radarr-2");
        request.DestinationLibraryId.Should().Be(libraryId);
        request.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Submit_ShouldLeaveTheRequestWaiting_WhenTheLibraryAskedLostItsDestination()
    {
        var source = Substitute.For<IMediaRequestFulfillerSource>();
        var processor = ProcessorWith(source);
        var gone = Guid.NewGuid();
        source.FindForAsync(MediaType.Movie, gone, 9, Arg.Any<CancellationToken>()).Returns((IMediaRequestFulfiller?)null);
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        var request = _bed.AddRequest(MediaType.Movie, "603", MediaRequestStatus.Approved);
        request.DestinationLibraryId = gone;
        request.QualityProfileId = 9;
        request.QualityProfileName = "UHD";

        (await processor.SubmitAsync(request)).Should().BeFalse();

        request.Status.Should().Be(MediaRequestStatus.Approved, "the requester sees it accepted, not failed");
        request.DestinationLibraryId.Should().Be(gone);
        request.QualityProfileName.Should().Be("UHD");
        request.FulfillerName.Should().BeNull();
        request.FulfillerReference.Should().BeNull();
    }

    [Test]
    public async Task Submit_ShouldGiveTheDefaultLibrary_ToARequestMadeWithoutOne()
    {
        var source = Substitute.For<IMediaRequestFulfillerSource>();
        var processor = ProcessorWith(source);
        var library = Guid.NewGuid();
        var fulfiller = Fulfiller("radarr", library);
        source.FindForAsync(MediaType.Movie, null, null, Arg.Any<CancellationToken>()).Returns(fulfiller);
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
        var request = _bed.AddRequest(MediaType.Movie, "603", MediaRequestStatus.Approved);

        (await processor.SubmitAsync(request)).Should().BeTrue();

        request.DestinationLibraryId.Should().Be(library);
        request.FulfillerReference.Should().Be("42");
    }

    [Test]
    public async Task ApproveArtist_ShouldGiveEveryAlbumTheLibraryAndProfileOfTheArtist()
    {
        _bed.AddMusicArtist("a1", "Daft Punk");
        _bed.SetReleases("a1", _bed.AddMusicAlbum("r1", "Discovery", "a1"), _bed.AddMusicAlbum("r2", "Homework", "a1"));
        var artist = _bed.AddRequest(MediaType.MusicArtist, "a1");
        artist.ReleaseKinds = MusicReleaseKinds.Album;
        var libraryId = _bed.AddLibrary("Classical", LibraryMediaType.Music).Id;
        artist.DestinationLibraryId = libraryId;
        artist.QualityProfileId = 3;
        artist.QualityProfileName = "Lossless";
        await _bed.SaveAsync();

        await _bed.Processor.ApproveAsync(artist, _bed.UserId);
        await _bed.SaveAsync();

        var albums = await _bed.Context.MediaRequests.Where(r => r.ParentRequestId == artist.Id).ToListAsync();
        albums.Should().HaveCount(2).And.OnlyContain(a =>
            a.DestinationLibraryId == libraryId && a.QualityProfileId == 3 && a.QualityProfileName == "Lossless");
    }

    [Test]
    public async Task Follow_ShouldAskInTheLibraryOfTheRequestItWasStartedWith()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddSerieTitle("1399", "Frieren", "1", (1, 10, new DateOnly(2020, 1, 1)), (2, 8, today.AddDays(30)));
        var series = _bed.AddLibrary("Series", LibraryMediaType.Serie);
        var anime = _bed.AddLibrary("Anime", LibraryMediaType.Serie);
        _bed.AddDestination(series.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        _bed.AddDestination(anime.Id, LibraryMediaType.Serie, "sonarr", qualityProfileId: 5, seriesType: SonarrSeriesTypes.Anime);
        var origin = _bed.AddRequest(MediaType.Serie, "1399", MediaRequestStatus.Available);
        origin.Seasons = "1";
        origin.DestinationLibraryId = anime.Id;
        origin.QualityProfileId = 7;
        origin.QualityProfileName = "Bluray";
        _bed.Context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = "1399",
            Title = "Frieren",
            IsActive = true,
            ActivatedAt = _bed.Time.GetUtcNow(),
            RequestId = origin.Id
        });
        await _bed.SaveAsync();

        (await _bed.SerieFollows.CheckUpcomingAsync()).Should().Be(1);

        var asked = await _bed.Context.MediaRequests.SingleAsync(r => r.FromFollow);
        asked.DestinationLibraryId.Should().Be(anime.Id);
        asked.QualityProfileId.Should().Be(7);
    }

    [Test]
    public async Task Follow_ShouldAskInTheDefaultLibrary_WhenItsOwnHasNoDestination()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddSerieTitle("1399", "Frieren", "1", (1, 8, today.AddDays(30)));
        var series = _bed.AddLibrary("Series", LibraryMediaType.Serie);
        _bed.AddDestination(series.Id, LibraryMediaType.Serie, "sonarr", isDefault: true, qualityProfileId: 6, qualityProfileName: "HD");
        _bed.Context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = "1399",
            Title = "Frieren",
            IsActive = true,
            ActivatedAt = _bed.Time.GetUtcNow()
        });
        await _bed.SaveAsync();

        await _bed.SerieFollows.CheckUpcomingAsync();

        var asked = await _bed.Context.MediaRequests.SingleAsync();
        asked.DestinationLibraryId.Should().Be(series.Id);
        asked.QualityProfileName.Should().Be("HD");
    }

    private MediaRequestProcessor ProcessorWith(IMediaRequestFulfillerSource source) =>
        new(_bed.Context, source, _bed.ExternalCatalog, _bed.Music, _bed.Notifier, _bed.Time, _bed.Library,
            NullLogger<MediaRequestProcessor>.Instance);

    private static IMediaRequestFulfiller Fulfiller(string name, Guid libraryId)
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns(name);
        fulfiller.LibraryId.Returns(libraryId);
        fulfiller.Supports(Arg.Any<MediaType>()).Returns(true);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("42");
        return fulfiller;
    }
}
