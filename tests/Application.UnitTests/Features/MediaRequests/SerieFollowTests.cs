using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.ApproveSerieFollow;
using K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;
using K7.Server.Application.Features.MediaRequests.Commands.StopSerieFollow;
using K7.Server.Application.Features.MediaRequests.Queries.GetSerieRequestOptions;
using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The follows of a series: started, accepted, stopped, and the seasons they ask for.</summary>
[TestFixture]
public class SerieFollowTests
{
    private const string Show = "1399";

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private FollowSerieCommandHandler FollowHandler() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Policy, _bed.SerieFollows, _bed.Gate);

    private SerieFollow AddFollow(SerieFollowKind kind, Guid? userId = null, bool active = true, DateTimeOffset? activatedAt = null)
    {
        var follow = new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? _bed.UserId,
            Kind = kind,
            ProviderName = "tmdb",
            ExternalId = Show,
            Title = "Glass Orchard",
            IsActive = active,
            ActivatedAt = active ? activatedAt ?? _bed.Time.GetUtcNow() : null
        };
        _bed.Context.SerieFollows.Add(follow);
        return follow;
    }

    // ---- Started alone -----------------------------------------------------------------

    [Test]
    public async Task Follow_ShouldWaitForAnAdministrator_WhenRequestsAreNotApprovedAutomatically()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 10, null));

        var follows = await FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        follows.Should().ContainSingle().Which.Should().Match<SerieFollowDto>(f =>
            f.Kind == SerieFollowKind.Upcoming && !f.IsActive && f.UserId == _bed.UserId && f.CanStop);
        (await _bed.Context.SerieFollows.SingleAsync()).RequestId.Should().BeNull();
    }

    [Test]
    public async Task Follow_ShouldStartAtOnce_ForAnAdministrator()
    {
        _bed.SetRole(Roles.Administrator);
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 10, null));

        var follows = await FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowWhileWatching = true }), CancellationToken.None);

        follows.Should().ContainSingle().Which.IsActive.Should().BeTrue();
    }

    [Test]
    public async Task Follow_ShouldRefuseAsAlreadyRequested_WhenTheSeriesHasThatFollow()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 10, null));
        AddFollow(SerieFollowKind.Upcoming, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.AlreadyRequested);
    }

    [Test]
    public async Task Follow_ShouldRefuseAsNotAllowed_WithoutTheRightOfTheFollow()
    {
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { SerieRights = [MediaRequestRights.SerieUpcoming] });
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 10, null));

        var act = () => FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowWhileWatching = true }), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedFollow);
    }

    [Test]
    public void FollowValidator_ShouldAskForAtLeastOneFollow()
    {
        var validator = new FollowSerieCommandValidator();

        validator.Validate(new FollowSerieCommand(Show, new SerieFollowRequest())).IsValid.Should().BeFalse();
        validator.Validate(new FollowSerieCommand("", new SerieFollowRequest { FollowUpcomingSeasons = true })).IsValid.Should().BeFalse();
        validator.Validate(new FollowSerieCommand(Show, new SerieFollowRequest { FollowUpcomingSeasons = true })).IsValid.Should().BeTrue();
    }

    // ---- Accepted and stopped ----------------------------------------------------------

    [Test]
    public async Task Approve_ShouldStartAWaitingFollow()
    {
        var follow = AddFollow(SerieFollowKind.Upcoming, active: false);
        await _bed.SaveAsync();

        var dto = await new ApproveSerieFollowCommandHandler(_bed.Context, _bed.Time, _bed.SettingsService, _bed.Names)
            .Handle(new ApproveSerieFollowCommand(follow.Id), CancellationToken.None);

        dto.IsActive.Should().BeTrue();
        (await _bed.Context.SerieFollows.SingleAsync()).ActivatedAt.Should().Be(_bed.Time.GetUtcNow());
    }

    [Test]
    public async Task Approve_ShouldRefuse_WhenRequestsAreSwitchedOff()
    {
        var follow = AddFollow(SerieFollowKind.Upcoming, active: false);
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };

        var act = () => new ApproveSerieFollowCommandHandler(_bed.Context, _bed.Time, _bed.SettingsService, _bed.Names)
            .Handle(new ApproveSerieFollowCommand(follow.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        (await _bed.Context.SerieFollows.SingleAsync()).IsActive.Should().BeFalse();
    }

    [Test]
    public async Task Read_ShouldNameAnotherMember_OnlyToAnAdministrator()
    {
        var other = _bed.Catalog.AddOtherUser();
        AddFollow(SerieFollowKind.Upcoming, other);
        AddFollow(SerieFollowKind.Watching);
        await _bed.SaveAsync();

        var member = await _bed.SerieFollows.ReadAsync("tmdb", Show, _bed.UserId, isAdministrator: false);
        var admin = await _bed.SerieFollows.ReadAsync("tmdb", Show, _bed.UserId, isAdministrator: true);

        member.Single(f => f.Kind == SerieFollowKind.Upcoming).Should().Match<SerieFollowDto>(
            f => f.UserId == Guid.Empty && f.UserName == null && !f.IsOwn);
        member.Single(f => f.Kind == SerieFollowKind.Watching).IsOwn.Should().BeTrue();
        admin.Single(f => f.Kind == SerieFollowKind.Upcoming).UserName.Should().Be($"user-{other}");
    }

    [Test]
    public async Task Stop_ShouldRemoveTheFollow_ForItsAuthor()
    {
        var follow = AddFollow(SerieFollowKind.Watching);
        await _bed.SaveAsync();

        await new StopSerieFollowCommandHandler(_bed.Context, _bed.CurrentUser).Handle(new StopSerieFollowCommand(follow.Id), CancellationToken.None);

        (await _bed.Context.SerieFollows.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Stop_ShouldNotFindTheFollow_ForAnotherAccount()
    {
        var follow = AddFollow(SerieFollowKind.Watching, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => new StopSerieFollowCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new StopSerieFollowCommand(follow.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        (await _bed.Context.SerieFollows.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Stop_ShouldRemoveTheFollowOfAnyone_ForAnAdministrator()
    {
        var follow = AddFollow(SerieFollowKind.Watching, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        await new StopSerieFollowCommandHandler(_bed.Context, _bed.CurrentUser).Handle(new StopSerieFollowCommand(follow.Id), CancellationToken.None);

        (await _bed.Context.SerieFollows.CountAsync()).Should().Be(0);
    }

    // ---- Upcoming seasons --------------------------------------------------------------

    [Test]
    public async Task CheckUpcoming_ShouldAskTheSeasonsAnnouncedSinceTheFollowStarted_InTheNameOfItsAuthor()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 1 };
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 10, new DateOnly(2020, 1, 1)), (2, 8, today.AddDays(30)), (3, 0, null));
        AddFollow(SerieFollowKind.Upcoming);
        await _bed.SaveAsync();

        var asked = await _bed.SerieFollows.CheckUpcomingAsync();

        asked.Should().Be(1);
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.Should().Match<MediaRequest>(r =>
            r.Seasons == "2" && r.FromFollow && r.Status == MediaRequestStatus.Approved && r.UserId == _bed.UserId);
        var access = await _bed.Access.GetAsync();
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, access)).Should().Be(1, "a follow asks outside the quota");
    }

    [Test]
    public async Task CheckUpcoming_ShouldNotAskAgain_ASeasonAnAdministratorRefused()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 8, today));
        AddFollow(SerieFollowKind.Upcoming);
        _bed.AddRequest(MediaType.Serie, Show, MediaRequestStatus.Declined).Seasons = "1";
        await _bed.SaveAsync();

        (await _bed.SerieFollows.CheckUpcomingAsync()).Should().Be(0);
    }

    [Test]
    public async Task CheckUpcoming_ShouldLeaveAWaitingFollowAlone()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 8, today));
        AddFollow(SerieFollowKind.Upcoming, active: false);
        await _bed.SaveAsync();

        (await _bed.SerieFollows.CheckUpcomingAsync()).Should().Be(0);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    // ---- While watching ----------------------------------------------------------------

    [Test]
    public async Task OnWatched_ShouldAskTheNextSeason_WhenTwoEpisodesAreLeftInTheLastSeason()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 3, null), (2, 4, null), (3, 4, null));
        var (serieId, episodes) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 3), (2, 4));
        var viewer = _bed.Catalog.AddOtherUser();
        AddFollow(SerieFollowKind.Watching);
        _bed.Catalog.AddCompletedState(episodes[2][0], userId: viewer);
        _bed.Catalog.AddCompletedState(episodes[2][1], userId: viewer);
        await _bed.SaveAsync();

        var request = await _bed.SerieFollows.OnWatchedAsync(viewer, serieId);

        request.Should().NotBeNull("any account watching counts");
        request!.Seasons.Should().Be("3");
        request.UserId.Should().Be(_bed.UserId, "the follow asks in the name of its author");
        request.FromFollow.Should().BeTrue();
    }

    [Test]
    public async Task OnWatched_ShouldWait_WhileMoreThanTwoEpisodesAreLeft()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 4, null), (2, 4, null));
        var (serieId, episodes) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 4));
        AddFollow(SerieFollowKind.Watching);
        _bed.Catalog.AddCompletedState(episodes[1][0]);
        await _bed.SaveAsync();

        (await _bed.SerieFollows.OnWatchedAsync(_bed.UserId, serieId)).Should().BeNull();
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task OnWatched_ShouldDoNothing_WhenTheProviderKnowsNoNextSeason()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null));
        var (serieId, episodes) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        AddFollow(SerieFollowKind.Watching);
        _bed.Catalog.AddCompletedState(episodes[1][0]);
        await _bed.SaveAsync();

        (await _bed.SerieFollows.OnWatchedAsync(_bed.UserId, serieId)).Should().BeNull();
    }

    [Test]
    public async Task OnWatched_ShouldDoNothing_WithoutAFollowWhileWatching()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        AddFollow(SerieFollowKind.Upcoming);
        await _bed.SaveAsync();

        (await _bed.SerieFollows.OnWatchedAsync(_bed.UserId, serieId)).Should().BeNull();
    }

    // ---- Options of a series of the catalog --------------------------------------------

    [Test]
    public async Task GetSerieRequestOptions_ShouldListTheSeasonsAndTheFollows_OfASeriesOfTheCatalog()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        AddFollow(SerieFollowKind.Watching, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var guard = Substitute.For<IMediaAccessGuard>();
        var handler = new GetSerieRequestOptionsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.Access, guard, _bed.ExternalCatalog, _bed.SerieOptions, _bed.Destinations, _bed.Policy);

        var options = await handler.Handle(new GetSerieRequestOptionsQuery(serieId), CancellationToken.None);

        options.ExternalId.Should().Be(Show);
        options.Seasons.Select(s => s.State).Should().Equal(ExternalSeasonState.Present, ExternalSeasonState.Absent);
        options.Follows.Should().ContainSingle().Which.CanStop.Should().BeFalse("only its author or an administrator stops a follow");
        options.RequestRights.Should().BeEquivalentTo(MediaRequestRights.Series);
        options.CanRequest.Should().BeTrue();
        await guard.Received(1).EnsureAccessAsync(serieId, Arg.Any<CancellationToken>());
    }

    private GetSerieRequestOptionsQueryHandler OptionsHandler() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, Substitute.For<IMediaAccessGuard>(), _bed.ExternalCatalog, _bed.SerieOptions, _bed.Destinations, _bed.Policy);

    [TestCase(false, true)]
    [TestCase(true, false)]
    public async Task GetSerieRequestOptions_ShouldAnswer_WhenDiscoverIsOffForSeries(bool discover, bool serieDiscover)
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { DiscoverEnabled = discover, SerieDiscoverEnabled = serieDiscover };

        var options = await OptionsHandler().Handle(new GetSerieRequestOptionsQuery(serieId), CancellationToken.None);

        options.CanRequest.Should().BeTrue("completing a series of the catalog is an action of the catalog");
        options.Seasons.Should().Contain(s => s.CanRequest);
    }

    [TestCase(false, true)]
    [TestCase(true, false)]
    public async Task GetSerieRequestOptions_ShouldRefuse_WhenRequestsAreOffForSeries(bool requests, bool serieRequests)
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = requests, SerieRequestsEnabled = serieRequests };

        var act = () => OptionsHandler().Handle(new GetSerieRequestOptionsQuery(serieId), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task GetSerieRequestOptions_ShouldOfferAFollow_WhenTheServerHasEverySeason()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        await _bed.SaveAsync();
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { SerieRights = [MediaRequestRights.SerieWatching] });

        var options = await OptionsHandler().Handle(new GetSerieRequestOptionsQuery(serieId), CancellationToken.None);

        options.Seasons.Should().NotContain(s => s.CanRequest);
        options.CanRequest.Should().BeTrue("following as it is watched is left, and asks nothing now");

        var follows = await FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowWhileWatching = true }), CancellationToken.None);
        follows.Should().ContainSingle().Which.Kind.Should().Be(SerieFollowKind.Watching);
    }

    [Test]
    public async Task GetSerieRequestOptions_ShouldOfferNothing_WhenTheOnlyFollowAllowedIsTaken()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null));
        var (serieId, _) = _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        AddFollow(SerieFollowKind.Watching, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { SerieRights = [MediaRequestRights.SerieWatching] });

        var options = await OptionsHandler().Handle(new GetSerieRequestOptionsQuery(serieId), CancellationToken.None);

        options.CanRequest.Should().BeFalse();
    }

    [Test]
    public async Task Follow_ShouldStart_OnASeriesOfTheCatalog_WhenDiscoverIsOffForSeries()
    {
        _bed.AddSerieTitle(Show, "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 2));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        var follows = await FollowHandler().Handle(
            new FollowSerieCommand(Show, new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        follows.Should().ContainSingle();
    }
}
