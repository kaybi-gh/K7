using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>An administrator sends a waiting request to another library, or with another profile, when approving it.</summary>
[TestFixture]
public class RequestApprovalDestinationTests
{
    private DiscoveryTestBed _bed = null!;
    private ApproveMediaRequestCommandHandler _approve = null!;
    private Guid _films;
    private Guid _uhd;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        _approve = new ApproveMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        _bed.Settings = _bed.Settings with
        {
            Services =
            [
                new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "movie-key" },
                new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", ApiKey = "music-key" }
            ]
        };
        _bed.Api.ReadOptionsAsync(Arg.Any<ArrConnection>(), Arg.Any<CancellationToken>()).Returns(new ArrConnectionResultDto
        {
            Success = true,
            QualityProfiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }, new ArrQualityProfileDto { Id = 9, Name = "UHD" }]
        });
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true, qualityProfileId: 4, qualityProfileName: "HD");
        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr", qualityProfileId: 9, qualityProfileName: "UHD");
        await _bed.SaveAsync();
        (_films, _uhd) = (films.Id, uhd.Id);
        _bed.SetRole(Roles.Administrator);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private async Task<MediaRequest> WaitingAsync(MediaRequestStatus status = MediaRequestStatus.Pending)
    {
        var request = _bed.AddRequest(MediaType.Movie, "603", status, userId: _bed.Catalog.AddOtherUser());
        request.DestinationLibraryId = _films;
        request.QualityProfileId = 4;
        request.QualityProfileName = "HD";
        await _bed.SaveAsync();
        return request;
    }

    [Test]
    public async Task Approve_ShouldSendTheRequestToAnotherLibrary_WithItsProfile()
    {
        var request = await WaitingAsync();

        var dto = await _approve.Handle(new ApproveMediaRequestCommand(request.Id, _uhd), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.DestinationLibraryId.Should().Be(_uhd);
        dto.DestinationLibraryTitle.Should().Be("Films 4K");
        dto.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Approve_ShouldKeepAnotherProfileOfTheService_WithItsName()
    {
        var request = await WaitingAsync(MediaRequestStatus.Failed);

        await _approve.Handle(new ApproveMediaRequestCommand(request.Id, QualityProfileId: 9), CancellationToken.None);

        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
        saved.DestinationLibraryId.Should().Be(_films);
        saved.QualityProfileId.Should().Be(9);
        saved.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Approve_ShouldRefuseAProfileTheServiceDoesNotList()
    {
        var request = await WaitingAsync();

        var act = () => _approve.Handle(new ApproveMediaRequestCommand(request.Id, QualityProfileId: 42), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.ProfileNotAvailable);
        (await _bed.Context.MediaRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id)).Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Approve_ShouldRefuseALibraryWithNoDestination()
    {
        var request = await WaitingAsync();
        var shorts = _bed.AddLibrary("Shorts", LibraryMediaType.Movie);
        await _bed.SaveAsync();

        var act = () => _approve.Handle(new ApproveMediaRequestCommand(request.Id, shorts.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.DestinationNotAvailable);
    }

    [Test]
    public async Task Approve_ShouldNotMoveARequestAlreadyApproved()
    {
        var request = await WaitingAsync(MediaRequestStatus.Approved);

        var act = () => _approve.Handle(new ApproveMediaRequestCommand(request.Id, _uhd), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.DestinationNotAvailable);
    }

    [Test]
    public async Task Approve_ShouldMoveAnApprovedRequest_WhoseLibraryLostItsDestination()
    {
        var request = await WaitingAsync(MediaRequestStatus.Approved);
        _bed.Context.LibraryRequestDestinations.RemoveRange(_bed.Context.LibraryRequestDestinations.Where(d => d.LibraryId == _films));
        await _bed.SaveAsync();

        var dto = await _approve.Handle(new ApproveMediaRequestCommand(request.Id, _uhd), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.DestinationLibraryId.Should().Be(_uhd);
        dto.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Approve_ShouldKeepTheRequestWaiting_WhenItsLibraryLostItsDestination()
    {
        var request = await WaitingAsync();
        _bed.Context.LibraryRequestDestinations.RemoveRange(_bed.Context.LibraryRequestDestinations.Where(d => d.LibraryId == _films));
        await _bed.SaveAsync();
        (await _bed.Context.LibraryRequestDestinations.SingleAsync(d => d.LibraryId == _uhd)).IsDefault = true;
        await _bed.SaveAsync();
        var radarr = Substitute.For<IMediaServiceDriver>();
        radarr.Kind.Returns(MediaServiceKinds.Radarr);
        radarr.IsReady(Arg.Any<MediaServiceDto>(), Arg.Any<MediaServiceRouteDto>()).Returns(true);
        radarr.SubmitAsync(Arg.Any<MediaServiceDto>(), Arg.Any<MediaServiceRouteDto>(), Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>())
            .Returns("42");
        var processor = new MediaRequestProcessor(
            _bed.Context,
            new ConfiguredFulfillerSource(_bed.SettingsService, _bed.Context, [radarr]),
            _bed.ExternalCatalog,
            _bed.Music,
            _bed.Notifier,
            _bed.Time,
            _bed.Library,
            NullLogger<MediaRequestProcessor>.Instance);
        var events = new MediaRequestEventPublisher(
            _bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        var approve = new ApproveMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await approve.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.DestinationLibraryId.Should().Be(_films, "it is not sent to the default library behind the back of the administrator");
        dto.Fulfiller.Should().BeNull();
        await radarr.DidNotReceive().SubmitAsync(
            Arg.Any<MediaServiceDto>(), Arg.Any<MediaServiceRouteDto>(), Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Approve_ShouldSendTheAlbumsOfAnArtistWhereTheArtistGoes()
    {
        var music = _bed.AddLibrary("Music", LibraryMediaType.Music);
        var lossless = _bed.AddLibrary("Lossless", LibraryMediaType.Music);
        _bed.AddDestination(music.Id, LibraryMediaType.Music, "lidarr", isDefault: true, qualityProfileId: 4, qualityProfileName: "HD");
        _bed.AddDestination(lossless.Id, LibraryMediaType.Music, "lidarr", qualityProfileId: 9, qualityProfileName: "UHD");
        var artist = _bed.AddRequest(MediaType.MusicArtist, "artist-1");
        artist.DestinationLibraryId = music.Id;
        var album = _bed.AddRequest(MediaType.MusicAlbum, "album-1");
        album.ParentRequestId = artist.Id;
        album.DestinationLibraryId = music.Id;
        await _bed.SaveAsync();

        await _approve.Handle(new ApproveMediaRequestCommand(artist.Id, lossless.Id), CancellationToken.None);

        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync(r => r.Id == album.Id);
        saved.DestinationLibraryId.Should().Be(lossless.Id);
        saved.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task List_ShouldSayARequestLostTheDestinationOfItsLibrary()
    {
        var request = await WaitingAsync();
        _bed.Context.LibraryRequestDestinations.RemoveRange(_bed.Context.LibraryRequestDestinations.Where(d => d.LibraryId == _films));
        await _bed.SaveAsync();
        var list = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var dto = (await list.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None)).Requests.Single(r => r.Id == request.Id);

        dto.DestinationMissing.Should().BeTrue();
        dto.DestinationLibraryTitle.Should().Be("Films");
        RequestDestinationLabel.Of(dto).Should().Be("Films - HD");
    }

    [Test]
    public void ForViewer_ShouldHideWhereAnotherAccountSentItsTitle()
    {
        var dto = new MediaRequestDto
        {
            Id = Guid.NewGuid(),
            MediaType = MediaType.Movie,
            ExternalId = "603",
            Title = "The Matrix",
            Status = MediaRequestStatus.Pending,
            RequestedByUserId = Guid.NewGuid(),
            RequestedByName = "Alice",
            Created = _bed.Time.GetUtcNow(),
            DestinationLibraryId = _uhd,
            DestinationLibraryTitle = "Films 4K",
            QualityProfileId = 9,
            QualityProfileName = "UHD"
        };

        var other = dto.ForViewer(Guid.NewGuid(), isAdministrator: false);
        var own = dto.ForViewer(dto.RequestedByUserId, isAdministrator: false);

        RequestDestinationLabel.Of(other).Should().BeNull();
        other.DestinationLibraryId.Should().BeNull();
        RequestDestinationLabel.Of(own).Should().Be("Films 4K - UHD");
        RequestDestinationLabel.Of(dto.ForViewer(Guid.NewGuid(), isAdministrator: true)).Should().Be("Films 4K - UHD");
    }
}
