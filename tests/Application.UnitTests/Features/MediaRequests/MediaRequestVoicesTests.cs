using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeclineMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequests;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Several accounts on one request: adding a voice, the threshold, withdrawing, and what each account reads.</summary>
[TestFixture]
public class MediaRequestVoicesTests
{
    private DiscoveryTestBed _bed = null!;
    private IDomainEventPublisher _published = null!;
    private MediaRequestEventPublisher _events = null!;
    private MediaRequestVoices _voices = null!;
    private Guid _author;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _published = Substitute.For<IDomainEventPublisher>();
        _events = new MediaRequestEventPublisher(_bed.Names, _published, NullLogger<MediaRequestEventPublisher>.Instance);
        _voices = new MediaRequestVoices(_bed.Context);
        _author = _bed.Catalog.AddOtherUser();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private JoinMediaRequestCommandHandler Join() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Quota, _bed.Policy, _voices, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.Time, _bed.Names);

    private CreateMediaRequestCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);

    // A pending movie request of another account, with its author as its first row.
    private async Task<MediaRequest> AddPendingMovieAsync(string externalId = "10")
    {
        _bed.AddTitle(MediaType.Movie, externalId, "Dune");
        var request = _bed.AddRequest(MediaType.Movie, externalId, userId: _author);
        request.AddRequester(_author, request.RequestedAt);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();
        return request;
    }

    private IMediaRequestFulfiller AddRadarr()
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("radarr");
        fulfiller.Supports(Arg.Any<MediaType>()).Returns(call => call.Arg<MediaType>() == MediaType.Movie);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("42");
        _bed.Fulfillers.Add(fulfiller);
        return fulfiller;
    }

    [Test]
    public async Task Join_ShouldAddTheVoiceAndKeepTheRequestPending_WhenTheAccountWaitsForAnAdministrator()
    {
        var request = await AddPendingMovieAsync();

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
        dto.IsOwn.Should().BeTrue("an account that added its voice reads the request as its own");
        dto.RequesterCount.Should().Be(2);
        dto.Requesters.Should().BeEmpty("a member never reads the other accounts");
        dto.RequestedByUserId.Should().Be(_bed.UserId);
        dto.RequestedByName.Should().BeNull();
        var saved = await _bed.Context.MediaRequests.AsNoTracking().Include(r => r.Participants).SingleAsync();
        saved.UserId.Should().Be(_author, "the author still leads the request");
        saved.Participants.Select(p => p.UserId).Should().BeEquivalentTo([_author, _bed.UserId]);
        saved.Participants.Single(p => p.UserId == _bed.UserId).JoinedAt.Should().Be(_bed.Time.GetUtcNow());
        await _published.DidNotReceiveWithAnyArgs().PublishAsync(default!, default);
    }

    [Test]
    public async Task Join_ShouldApproveTheRequest_WhenTheAccountHasAutoApproval()
    {
        var request = await AddPendingMovieAsync();
        var radarr = AddRadarr();
        _bed.SetRole(Roles.Administrator);

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Approval.Should().Be(MediaRequestApproval.Voice);
        dto.Fulfiller.Should().Be("radarr");
        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync();
        saved.DecidedByUserId.Should().Be(_bed.UserId, "the voice that accepted it is kept");
        saved.Approval.Should().Be(MediaRequestApproval.Voice);
        await radarr.Received(1).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{_author}", MediaType.Movie, "10", MediaRequestStatus.Approved, Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.Movie, "10", MediaRequestStatus.Approved, Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(Arg.Any<MediaRequestApprovedEvent>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Join_ShouldApproveTheRequest_WhenTheServerApprovesOnItsOwn()
    {
        var request = await AddPendingMovieAsync();
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(1, "the voice approves the request, it makes no other");
    }

    [Test]
    public async Task Join_ShouldApproveTheRequest_WhenTheThresholdIsReached()
    {
        _bed.Settings = _bed.Settings with { MovieApprovalThreshold = 2 };
        var request = await AddPendingMovieAsync();

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync();
        saved.Approval.Should().Be(MediaRequestApproval.Threshold);
        saved.DecidedByUserId.Should().BeNull("no account decided");
    }

    [Test]
    public async Task Join_ShouldKeepTheRequestPending_WhenTheThresholdIsNotReached()
    {
        _bed.Settings = _bed.Settings with { MovieApprovalThreshold = 3 };
        var request = await AddPendingMovieAsync();

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Join_ShouldNotApproveByThreshold_WhenAnAdministratorDeclinedTheTitleBefore()
    {
        _bed.Settings = _bed.Settings with { MovieApprovalThreshold = 2 };
        var refused = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined, _author);
        refused.DecidedByUserId = _author;
        var request = await AddPendingMovieAsync();

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending, "a title an administrator refused needs an administrator again");
        dto.RequesterCount.Should().Be(2);
    }

    [Test]
    public async Task Join_ShouldNotApproveByVoice_WhenAnAdministratorDeclinedTheTitleBefore()
    {
        var refused = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined, _author);
        refused.DecidedByUserId = _author;
        var request = await AddPendingMovieAsync();
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending, "the decline of an administrator holds, whatever the account may approve");
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenTheQuotaOfTheAccountIsUsedUp()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1, MovieApprovalThreshold = 2 };
        _bed.AddRequest(MediaType.Movie, "20");
        var request = await AddPendingMovieAsync();

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.QuotaExceeded);
        (await _bed.Context.MediaRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id)).Status
            .Should().Be(MediaRequestStatus.Pending, "the threshold never gets round a quota");
    }

    [Test]
    public async Task Join_ShouldCountTheVoiceInTheQuotaOfTheAccount()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 2 };
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Movie, access)).Should().Be(1);
        (await _bed.Quota.GetRemainingAsync(_author, MediaType.Movie, access)).Should().Be(1, "the author counts it on its own quota");
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenTheAccountAlreadyWaits()
    {
        var request = await AddPendingMovieAsync();
        _bed.SignInAs(_author);

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.AlreadyRequested);
    }

    [TestCase(MediaRequestStatus.Approved)]
    [TestCase(MediaRequestStatus.Failed)]
    [TestCase(MediaRequestStatus.Declined)]
    public async Task Join_ShouldRefuse_WhenTheRequestNoLongerWaits(MediaRequestStatus status)
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var request = _bed.AddRequest(MediaType.Movie, "10", status, _author);
        await _bed.SaveAsync();

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotPending);
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenTheAccountMayNotAskForThatKind()
    {
        var request = await AddPendingMovieAsync();
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Movies = [] } };

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowed);
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenRequestsAreOff()
    {
        var request = await AddPendingMovieAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenTheLibraryOfTheRequestIsHiddenFromTheAccount()
    {
        var library = _bed.AddLibrary("Kids", LibraryMediaType.Movie);
        var request = await AddPendingMovieAsync();
        var tracked = await _bed.Context.MediaRequests.SingleAsync();
        tracked.DestinationLibraryId = library.Id;
        _bed.Context.UserLibraryExclusions.Add(new K7.Server.Domain.Entities.Users.UserLibraryExclusion
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            LibraryId = library.Id,
            IsAdminExcluded = true
        });
        await _bed.SaveAsync();

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.DestinationNotAvailable);
    }

    [Test]
    public async Task Join_ShouldCostTheSeasonsOfTheRequest_ForASeries()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 2 };
        _bed.AddSerieTitle("30", "Severance", "371980", (1, 9, null), (2, 10, null), (3, 10, null));
        var request = _bed.AddRequest(MediaType.Serie, "30", userId: _author);
        request.Seasons = "1,2";
        request.AddRequester(_author, request.RequestedAt);
        await _bed.SaveAsync();

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Seasons.Should().Equal(1, 2);
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, await _bed.Access.GetAsync())).Should().Be(0);
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenTheSeasonsOfTheRequestAreMoreThanTheQuotaLeft()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 1 };
        _bed.AddSerieTitle("30", "Severance", "371980", (1, 9, null), (2, 10, null));
        var request = _bed.AddRequest(MediaType.Serie, "30", userId: _author);
        request.Seasons = "1,2";
        await _bed.SaveAsync();

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.QuotaExceeded);
    }

    [Test]
    public async Task Create_ShouldMakeTheAuthorTheFirstAccountWaiting()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.RequesterCount.Should().Be(1);
        dto.IsOwn.Should().BeTrue();
        var participant = await _bed.Context.MediaRequestParticipants.AsNoTracking().SingleAsync();
        participant.UserId.Should().Be(_bed.UserId);
        participant.JoinedAt.Should().Be(_bed.Time.GetUtcNow());
    }

    [Test]
    public async Task Create_ShouldKeepTheAutoApprovalOfTheAuthor()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await _bed.Context.MediaRequests.AsNoTracking().SingleAsync()).Approval.Should().Be(MediaRequestApproval.AutoApproval);
    }

    [Test]
    public async Task Leave_ShouldKeepTheRequestForTheOthers_WhenAJoinedAccountWithdraws()
    {
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        _bed.Context.ChangeTracker.Clear();

        await new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance)).Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        var saved = await _bed.Context.MediaRequests.AsNoTracking().Include(r => r.Participants).SingleAsync();
        saved.UserId.Should().Be(_author);
        saved.Participants.Select(p => p.UserId).Should().Equal(_author);
    }

    [Test]
    public async Task Leave_ShouldHandTheRequestToTheEarliestOther_WhenTheAuthorWithdraws()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 5 };
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        _bed.Context.ChangeTracker.Clear();
        _bed.SignInAs(_author);

        await new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance)).Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        var saved = await _bed.Context.MediaRequests.AsNoTracking().Include(r => r.Participants).SingleAsync();
        saved.UserId.Should().Be(_bed.UserId, "the request stays for the account that is left");
        saved.Participants.Select(p => p.UserId).Should().Equal(_bed.UserId);
        (await _bed.Quota.GetRemainingAsync(_author, MediaType.Movie, await _bed.Access.GetAsync()))
            .Should().Be(5, "a withdrawn voice no longer counts, as a cancelled request");
    }

    [Test]
    public async Task Leave_ShouldRemoveTheRequest_WhenTheLastAccountWithdraws()
    {
        var request = await AddPendingMovieAsync();
        _bed.SignInAs(_author);

        await new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance)).Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
        (await _bed.Context.MediaRequestParticipants.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Leave_ShouldReadAsMissing_ForAnAccountThatDoesNotWait()
    {
        var request = await AddPendingMovieAsync();

        var act = () => new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance)).Handle(new DeleteMediaRequestCommand(request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task MyRequests_ShouldListTheRequestsTheAccountJoined_AsItsOwn()
    {
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        var handler = new GetMyMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, _bed.Names);

        var list = await handler.Handle(new GetMyMediaRequestsQuery(), CancellationToken.None);

        var dto = list.Should().ContainSingle().Subject;
        dto.Id.Should().Be(request.Id);
        dto.IsOwn.Should().BeTrue();
        dto.RequesterCount.Should().Be(2);
        dto.RequestedByUserId.Should().NotBe(_author, "the id of the author is never sent to a member");
        dto.Requesters.Should().BeEmpty();
    }

    [Test]
    public async Task AdminList_ShouldCountAndNameTheAccountsWaiting()
    {
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        _bed.SetRole(Roles.Administrator);
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        var dto = result.Requests.Should().ContainSingle().Subject;
        dto.RequesterCount.Should().Be(2);
        dto.Requesters.Select(r => r.Name).Should().Equal($"user-{_author}", "viewer");
    }

    [Test]
    public async Task AdminList_ShouldNameTheVoiceThatApprovedTheRequest()
    {
        var request = await AddPendingMovieAsync();
        _bed.SetRole(Roles.Administrator);
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        var dto = result.Requests.Should().ContainSingle().Subject;
        dto.Approval.Should().Be(MediaRequestApproval.Voice);
        dto.DecidedByName.Should().Be("viewer");
    }

    [Test]
    public async Task Decline_ShouldTellEveryAccountWaiting()
    {
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        _bed.SetRole(Roles.Administrator);
        var handler = new DeclineMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Processor, _events, _bed.SettingsService, _bed.Names);

        await handler.Handle(new DeclineMediaRequestCommand(request.Id, null), CancellationToken.None);

        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{_author}", MediaType.Movie, "10", MediaRequestStatus.Declined, Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.Movie, "10", MediaRequestStatus.Declined, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Availability_ShouldTellEveryAccountWaiting_WhenTheTitleArrives()
    {
        var request = await AddPendingMovieAsync();
        await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        await _bed.Availability.CloseArrivedAsync();

        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{_author}", MediaType.Movie, "10", MediaRequestStatus.Available, Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.Movie, "10", MediaRequestStatus.Available, Arg.Any<CancellationToken>());
    }

    [Test]
    public void ForViewer_ShouldHideEveryAccount_FromAMemberThatDoesNotWait()
    {
        var other = Guid.NewGuid();
        var dto = Dto(_author, other) with { Approval = MediaRequestApproval.Voice, DecidedByName = "admin" };

        var read = dto.ForViewer(Guid.NewGuid(), isAdministrator: false);

        read.IsOwn.Should().BeFalse();
        read.RequestedByUserId.Should().Be(Guid.Empty);
        read.RequestedByName.Should().BeNull();
        read.Requesters.Should().BeEmpty();
        read.RequesterCount.Should().Be(2, "the number of accounts names nobody");
        read.Approval.Should().BeNull();
        read.DecidedByName.Should().BeNull();
    }

    [Test]
    public void ForViewer_ShouldReadTheRequestAsOwn_ForAnAccountThatJoined()
    {
        var joined = Guid.NewGuid();

        var read = Dto(_author, joined).ForViewer(joined, isAdministrator: false);

        read.IsOwn.Should().BeTrue();
        read.RequestedByUserId.Should().Be(joined);
        read.RequestedByName.Should().BeNull();
        read.Requesters.Should().BeEmpty();
        read.DestinationLibraryId.Should().BeNull("the author chose the library");
    }

    [Test]
    public void ForViewer_ShouldKeepTheAccounts_ForAnAdministrator()
    {
        var joined = Guid.NewGuid();

        var read = Dto(_author, joined).ForViewer(Guid.NewGuid(), isAdministrator: true);

        read.Requesters.Should().HaveCount(2);
        read.RequestedByName.Should().Be("author");
    }

    [TestCase(0, true)]
    [TestCase(1, false)]
    [TestCase(2, true)]
    [TestCase(100, true)]
    [TestCase(101, false)]
    [TestCase(-1, false)]
    public void SettingsValidator_ShouldTakeAThresholdOfTwoAccountsOrMore_OrOff(int threshold, bool valid)
    {
        var validator = new UpdateDiscoverySettingsCommandValidator();

        var result = validator.Validate(new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto { SerieApprovalThreshold = threshold }));

        result.Errors.Any(e => e.PropertyName.EndsWith(nameof(DiscoverySettingsDto.SerieApprovalThreshold), StringComparison.Ordinal))
            .Should().Be(!valid);
    }

    [Test]
    public void JoinValidator_ShouldRefuseAnEmptyId() =>
        new JoinMediaRequestCommandValidator().Validate(new JoinMediaRequestCommand(Guid.Empty)).IsValid.Should().BeFalse();

    private static MediaRequestDto Dto(Guid author, Guid joined) => new()
    {
        Id = Guid.NewGuid(),
        MediaType = MediaType.Movie,
        ExternalId = "10",
        Title = "Dune",
        Status = MediaRequestStatus.Pending,
        RequestedByUserId = author,
        RequestedByName = "author",
        RequesterCount = 2,
        Requesters =
        [
            new MediaRequestRequesterDto { UserId = author, Name = "author" },
            new MediaRequestRequesterDto { UserId = joined, Name = "joined" }
        ],
        Created = DateTimeOffset.UnixEpoch,
        DestinationLibraryId = Guid.NewGuid()
    };
}
