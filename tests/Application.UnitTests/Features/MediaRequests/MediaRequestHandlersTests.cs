using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeclineMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequests;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestHandlersTests
{
    private DiscoveryTestBed _bed = null!;
    private IDomainEventPublisher _published = null!;
    private MediaRequestEventPublisher _events = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _published = Substitute.For<IDomainEventPublisher>();
        _events = new MediaRequestEventPublisher(
            _bed.Names, _published, NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private IMediaRequestFulfiller AddFulfiller(string name, MediaType mediaType, bool configured = true)
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns(name);
        fulfiller.Supports(Arg.Any<MediaType>()).Returns(call => call.Arg<MediaType>() == mediaType);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("42");

        // A service that was not set up takes no kind of title.
        if (configured)
            _bed.Fulfillers.Add(fulfiller);

        return fulfiller;
    }

    [Test]
    public async Task Create_ShouldWaitForAnAdministrator_ByDefault()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var fulfiller = AddFulfiller("radarr", MediaType.Movie);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
        dto.Title.Should().Be("Dune");
        dto.RequestedByName.Should().Be("viewer");
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.UserId.Should().Be(_bed.UserId);
        request.RequestedAt.Should().Be(_bed.Time.GetUtcNow());
        await fulfiller.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestPendingEvent>(e => e.MediaTitle == "Dune" && e.UserName == "viewer" && e.RequestId == request.Id),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldHandTheTitleOver_WhenTheServerApprovesAutomatically()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        _bed.AddTitle(MediaType.Serie, "10", "Severance", tvdbId: "371980");
        AddFulfiller("radarr", MediaType.Movie);
        var sonarr = AddFulfiller("sonarr", MediaType.Serie);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Serie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Fulfiller.Should().Be("sonarr");
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.FulfillerReference.Should().Be("42");
        request.DecidedByUserId.Should().Be(_bed.UserId);
        await sonarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.MediaType == MediaType.Serie && t.TmdbId == "10" && t.TvdbId == "371980" && t.Title == "Severance"),
            Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestApprovedEvent>(e => e.FulfillerName == "sonarr" && e.MediaType == MediaType.Serie),
            Arg.Any<CancellationToken>());
        await _published.DidNotReceive().PublishAsync(Arg.Any<MediaRequestPendingEvent>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldApproveAtOnce_WhenAnAdministratorAsks()
    {
        _bed.SetRole(Roles.Administrator);
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Fulfiller.Should().BeNull("no service is configured: an administrator adds the title");
    }

    [Test]
    public async Task Create_ShouldSkipAServiceThatIsNotConfigured()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var radarr = AddFulfiller("radarr", MediaType.Movie, configured: false);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Fulfiller.Should().BeNull();
        await radarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldKeepTheRequestAsFailed_WhenTheServiceRefuses()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        radarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>())
            .Returns<Task<string>>(_ => throw new InvalidOperationException("Radarr HTTP 401"));

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Failed);
        dto.FailureReason.Should().BeNull("what the service answered can name an address of the server: it is for administrators");
        (await _bed.Context.MediaRequests.AsNoTracking().SingleAsync()).FailureReason.Should().Be("Radarr HTTP 401");
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestFailedEvent>(e => e.Reason == "Radarr HTTP 401"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheServerHasTheTitle()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyInCatalog);
        await _published.DidNotReceiveWithAnyArgs().PublishAsync(default!, default);
    }

    [TestCase(MediaRequestStatus.Pending)]
    [TestCase(MediaRequestStatus.Approved)]
    [TestCase(MediaRequestStatus.Failed)]
    public async Task Create_ShouldRefuse_WhenSomeoneAlreadyAsked(MediaRequestStatus existing)
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", existing, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyRequested);
    }

    [Test]
    public async Task Create_ShouldAccept_WhenTheEarlierRequestWasRefused()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined);
        await _bed.SaveAsync();

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheQuotaIsUsedUp()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 2, MovieQuotaDays = 7 };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "20");
        _bed.AddRequest(MediaType.Movie, "21", MediaRequestStatus.Available);
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.QuotaExceeded);
    }

    [Test]
    public async Task Create_ShouldNotCountOldRefusedOrOtherKindsOfRequests_InTheQuota()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 2, MovieQuotaDays = 7, SerieQuotaLimit = 1 };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "20");
        _bed.AddRequest(MediaType.Movie, "21", requestedAt: _bed.Time.GetUtcNow().AddDays(-8));
        _bed.AddRequest(MediaType.Movie, "22", MediaRequestStatus.Declined);
        _bed.AddRequest(MediaType.Serie, "23");
        _bed.AddRequest(MediaType.Movie, "24", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Create_ShouldNotLimitAnAdministrator()
    {
        _bed.SetRole(Roles.Administrator);
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1 };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "20");
        await _bed.SaveAsync();

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenRequestsAreSwitchedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = false };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheTitleIsAboveTheAgeOfTheViewer()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Horror", contentRating: "R");
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Approve_ShouldHandTheTitleOverAndTellTheRequester()
    {
        var requester = _bed.Catalog.AddOtherUser();
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: requester);
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        var handler = new ApproveMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await handler.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Fulfiller.Should().Be("radarr");
        dto.DecidedAt.Should().Be(_bed.Time.GetUtcNow());
        await radarr.Received(1).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{requester}", MediaType.Movie, "10", MediaRequestStatus.Approved, Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestApprovedEvent>(e => e.RequestId == request.Id && e.FulfillerName == "radarr"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Approve_ShouldTryAgain_WhenTheRequestFailed()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Failed);
        request.FailureReason = "Radarr HTTP 401";
        await _bed.SaveAsync();
        AddFulfiller("radarr", MediaType.Movie);
        var handler = new ApproveMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await handler.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.FailureReason.Should().BeNull();
    }

    [Test]
    public async Task Approve_ShouldThrowNotFound_WhenTheRequestDoesNotExist()
    {
        var handler = new ApproveMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var act = () => handler.Handle(new ApproveMediaRequestCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Decline_ShouldKeepTheReasonAndTellTheRequester()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        var handler = new DeclineMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _events, _bed.SettingsService, _bed.Names);

        var dto = await handler.Handle(new DeclineMediaRequestCommand(request.Id, "  Not for this server  "), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Declined);
        dto.DeclineReason.Should().Be("Not for this server");
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.Movie, "10", MediaRequestStatus.Declined, Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestDeclinedEvent>(e => e.Reason == "Not for this server" && e.UserName == "viewer"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Decline_ShouldRefuse_WhenTheTitleIsAlreadyAvailable()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Available);
        await _bed.SaveAsync();
        var handler = new DeclineMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _events, _bed.SettingsService, _bed.Names);

        var act = () => handler.Handle(new DeclineMediaRequestCommand(request.Id, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnprocessableEntityException>();
        await _published.DidNotReceiveWithAnyArgs().PublishAsync(default!, default);
    }

    [Test]
    public async Task Create_ShouldKeepACopyOfThePoster_WhenTheTitleHasOne()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        var request = await _bed.Context.MediaRequests.Include(r => r.PosterPicture).SingleAsync();
        request.PosterPicture.Should().NotBeNull();
        request.PosterPicture!.Type.Should().Be(MetadataPictureType.Poster);
        request.PosterPicture.OriginalRemoteUri.Should().Be(new Uri("https://img/10.jpg"));
        request.PosterPicture.DomainEvents.OfType<MetadataPictureCreatedEvent>().Should().ContainSingle();

        // Until the copy is downloaded, the request shows the address at the provider.
        dto.PosterUrl.Should().Be("https://img/10.jpg");
    }

    [Test]
    public async Task GetMine_ShouldShowTheCopyOfThePoster_WhenItIsDownloaded()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10");
        request.PosterUrl = "https://coverartarchive.org/release/gone/front-500.jpg";
        MediaRequestPoster.Attach(request);
        request.PosterPicture!.LocalPath = "/metadatas/media-requests/poster.jpg";
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();
        var handler = new GetMyMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, _bed.Names);

        var requests = await handler.Handle(new GetMyMediaRequestsQuery(), CancellationToken.None);

        requests.Single().PosterUrl.Should().Be($"/api/metadata-pictures/{request.PosterPicture.Id}?size=Medium");
    }

    [Test]
    public async Task Delete_ShouldRemoveTheCopyOfThePoster()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10");
        request.PosterUrl = "https://img/10.jpg";
        MediaRequestPoster.Attach(request);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();
        var handler = new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance));

        await handler.Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        (await _bed.Context.MetadataPictures.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task Delete_ShouldLetTheAuthorTakeBackAPendingRequest()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        var handler = new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance));

        await handler.Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        (await _bed.Context.MediaRequests.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task Delete_ShouldRefuseTheAuthor_WhenSomeoneDecided()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        await _bed.SaveAsync();
        var handler = new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance));

        var act = () => handler.Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Delete_ShouldHideTheRequestOfSomeoneElse()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var handler = new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance));

        var act = () => handler.Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Delete_ShouldLetAnAdministratorRemoveAnyRequest()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var handler = new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance));

        await handler.Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        (await _bed.Context.MediaRequests.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task GetMine_ShouldOnlyListTheRequestsOfTheUser_LatestFirst()
    {
        _bed.AddRequest(MediaType.Movie, "10");
        _bed.AddRequest(MediaType.Movie, "11", requestedAt: _bed.Time.GetUtcNow().AddHours(1));
        _bed.AddRequest(MediaType.Movie, "12", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var handler = new GetMyMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, _bed.Names);

        var requests = await handler.Handle(new GetMyMediaRequestsQuery(), CancellationToken.None);

        requests.Select(r => r.ExternalId).Should().Equal("11", "10");
    }

    [Test]
    public async Task GetAdmin_ShouldListEveryRequestAndWhatWishCollectionsAskFor()
    {
        var second = _bed.Catalog.AddOtherUser();
        var third = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "10", userId: second);
        _bed.AddWish(MediaType.Movie, "20");
        _bed.AddWish(MediaType.Movie, "20", second);
        _bed.AddWish(MediaType.Movie, "20", third);
        _bed.AddWish(MediaType.Serie, "21", second);
        _bed.AddWish(MediaType.Movie, "10", third);
        // A title the server has is no longer something to add.
        _bed.AddWish(MediaType.Movie, "30");
        _bed.AddCatalogMovie("Owned", "30");
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        result.Requests.Should().ContainSingle().Which.RequestedByName.Should().Be($"user-{second}");
        result.Demand.Select(d => (d.ExternalId, d.UserCount)).Should().Equal(("20", 3), ("10", 1), ("21", 1));
        result.Demand.Single(d => d.ExternalId == "10").RequestStatus.Should().Be(MediaRequestStatus.Pending);
        result.RequestsTruncated.Should().BeFalse();
    }

    [Test]
    public async Task GetMine_ShouldListNothing_WhenRequestsAreSwitchedOff()
    {
        _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };
        var handler = new GetMyMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, _bed.Names);

        var requests = await handler.Handle(new GetMyMediaRequestsQuery(), CancellationToken.None);

        requests.Should().BeEmpty();
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(1, "the request is kept for when requests are on again");
    }

    [Test]
    public async Task GetAdmin_ShouldOnlyListTheProblems_WhenRequestsAreSwitchedOff()
    {
        _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        _bed.AddWish(MediaType.Movie, "20");
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        result.RequestsEnabled.Should().BeFalse();
        result.Requests.Should().BeEmpty();
        result.Demand.Should().BeEmpty();
        result.SerieFollows.Should().BeEmpty();
    }

    [Test]
    public async Task ApproveAndDecline_ShouldRefuse_WhenRequestsAreSwitchedOff()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        var approve = new ApproveMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);
        var decline = new DeclineMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _events, _bed.SettingsService, _bed.Names);

        var approving = () => approve.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);
        var declining = () => decline.Handle(new DeclineMediaRequestCommand(request.Id, null), CancellationToken.None);

        await approving.Should().ThrowAsync<ForbiddenAccessException>();
        await declining.Should().ThrowAsync<ForbiddenAccessException>();
        await radarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        (await _bed.Context.MediaRequests.SingleAsync()).Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task GetAdmin_ShouldSayTheListIsCut_WhenThereAreMoreRequestsThanItHolds()
    {
        for (var index = 0; index <= GetAdminMediaRequestsQueryHandler.MaxRequests; index++)
            _bed.AddRequest(MediaType.Movie, (1000 + index).ToString(System.Globalization.CultureInfo.InvariantCulture));
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        result.Requests.Should().HaveCount(GetAdminMediaRequestsQueryHandler.MaxRequests);
        result.RequestsTruncated.Should().BeTrue();
    }

    [TestCase(MediaType.MusicTrack, "10", false)]
    [TestCase(MediaType.SerieEpisode, "10", false)]
    [TestCase(MediaType.Movie, "", false)]
    [TestCase(MediaType.Serie, "10", true)]
    [TestCase(MediaType.MusicAlbum, "10", true)]
    [TestCase(MediaType.MusicArtist, "10", true)]
    public void Validator_ShouldOnlyTakeATitleThatCanBeAskedForWithAnIdentifier(MediaType mediaType, string externalId, bool expected)
    {
        var result = new CreateMediaRequestCommandValidator().Validate(new CreateMediaRequestCommand(mediaType, externalId));

        result.IsValid.Should().Be(expected);
    }

    [Test]
    public async Task Create_ShouldSaveTheRequest_BeforeItsServiceHearsAboutIt()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.SetRole(Roles.Administrator);
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        var savedWhenAsked = false;
        radarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            savedWhenAsked = _bed.Context.MediaRequests.AsNoTracking().Any(r => r.Status == MediaRequestStatus.Approved);
            return "42";
        });

        await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        savedWhenAsked.Should().BeTrue("a service must never fetch a title the server does not know it asked for");
    }

    [Test]
    public async Task Create_ShouldKeepTheRequestAsFailed_WhenItsServiceDoesNotAnswerInTime()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.SetRole(Roles.Administrator);
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        radarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Failed);
        dto.FailureReason.Should().Be(MediaRequestProcessor.TimedOut);
        var request = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync();
        request.Status.Should().Be(MediaRequestStatus.Failed);
        request.FulfillerName.Should().Be("radarr");
    }

    [Test]
    public async Task Create_ShouldStop_WhenTheCallerGaveUp()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.SetRole(Roles.Administrator);
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        using var gaveUp = new CancellationTokenSource();
        radarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns<string>(_ =>
        {
            gaveUp.Cancel();
            throw new OperationCanceledException(gaveUp.Token);
        });

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), gaveUp.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        var request = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync();
        request.Status.Should().Be(MediaRequestStatus.Approved, "the request was saved before its service was told, and is handed over again later");
    }

    [TestCase("010")]
    [TestCase("+10")]
    [TestCase(" 10")]
    public async Task Create_ShouldNotKnowTheTitle_WhenItsIdentifierIsSpelledAnotherWay(string externalId)
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, externalId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        (await _bed.Context.MediaRequests.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task Save_ShouldRefuseASecondOpenRequestOfATitle()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        _bed.AddRequest(MediaType.Movie, "10", userId: other);

        var act = () => _bed.SaveAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task Save_ShouldLetATitleBeAskedAgain_WhenItsRequestWasRefused()
    {
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined);
        await _bed.SaveAsync();
        _bed.AddRequest(MediaType.Movie, "10");

        var act = () => _bed.SaveAsync();

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task Approve_ShouldNotTellTheServiceTwice_WhenItAlreadyTookTheTitle()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        request.FulfillerName = "radarr";
        request.FulfillerReference = "42";
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        var handler = new ApproveMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await handler.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        await radarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        await _published.DidNotReceive().PublishAsync(Arg.Any<MediaRequestApprovedEvent>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Decline_ShouldRefuseTheAwaitedAlbumsOfAnArtist_AndLeaveTheOnesThatArrived()
    {
        const string artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
        var parent = _bed.AddRequest(MediaType.MusicArtist, artist, MediaRequestStatus.Approved);
        parent.FollowNewReleases = true;
        var awaited = _bed.AddRequest(MediaType.MusicAlbum, "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1", MediaRequestStatus.Approved);
        var refusedByService = _bed.AddRequest(MediaType.MusicAlbum, "11154665-89fb-3cdb-8f1c-f8d1c3f7a5a1", MediaRequestStatus.Failed);
        var arrived = _bed.AddRequest(MediaType.MusicAlbum, "22254665-89fb-3cdb-8f1c-f8d1c3f7a5a1", MediaRequestStatus.Available);
        foreach (var child in new[] { awaited, refusedByService, arrived })
            child.ParentRequestId = parent.Id;
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var handler = new DeclineMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _events, _bed.SettingsService, _bed.Names);

        await handler.Handle(new DeclineMediaRequestCommand(parent.Id, "Too much"), CancellationToken.None);

        parent.Status.Should().Be(MediaRequestStatus.Declined);
        parent.IsFollowing.Should().BeFalse();
        awaited.Status.Should().Be(MediaRequestStatus.Declined);
        awaited.DeclineReason.Should().Be("Too much");
        refusedByService.Status.Should().Be(MediaRequestStatus.Declined);
        arrived.Status.Should().Be(MediaRequestStatus.Available);
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTitlesOfThatKindCannotBeAskedFor()
    {
        _bed.Settings = _bed.Settings with { MovieRequestsEnabled = false };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddTitle(MediaType.Serie, "20", "Severance");

        var movie = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);
        var serie = await _create.Handle(new CreateMediaRequestCommand(MediaType.Serie, "20"), CancellationToken.None);

        await movie.Should().ThrowAsync<ForbiddenAccessException>();
        serie.Status.Should().Be(MediaRequestStatus.Pending);
    }
}
