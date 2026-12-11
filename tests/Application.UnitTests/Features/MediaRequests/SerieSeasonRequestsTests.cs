using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Requests for a series season by season: what is asked, what is refused, what it costs.</summary>
[TestFixture]
public class SerieSeasonRequestsTests
{
    private const string Show = "1399";
    private const string TvdbId = "121361";

    private DiscoveryTestBed _bed = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names,
            Substitute.For<IDomainEventPublisher>(),
            NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy,
            _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    // A series of three seasons of ten episodes, the specials aside.
    private void AddShow() =>
        _bed.AddSerieTitle(Show, "Glass Orchard", TvdbId, (0, 2, null), (1, 10, null), (2, 10, null), (3, 10, null));

    private Task<MediaRequestDto> AskAsync(MediaRequestOptions? options) =>
        _create.Handle(new CreateMediaRequestCommand(MediaType.Serie, Show, options), CancellationToken.None);

    private static MediaRequestOptions Seasons(params int[] seasons) => new() { Seasons = [.. seasons] };

    private IMediaRequestFulfiller AddSonarr()
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("sonarr");
        fulfiller.Supports(MediaType.Serie).Returns(true);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("7");
        _bed.Fulfillers.Add(fulfiller);
        return fulfiller;
    }

    // ---- What is asked -----------------------------------------------------------------

    [Test]
    public async Task Create_ShouldKeepTheTickedSeasons_WhenSeasonsAreAsked()
    {
        AddShow();

        var dto = await AskAsync(Seasons(3, 2));

        dto.Seasons.Should().Equal(2, 3);
        dto.WholeSeries.Should().BeFalse();
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.Seasons.Should().Be("2,3");
        request.WholeSeries.Should().BeFalse();
    }

    [Test]
    public async Task Create_ShouldAskEverySeasonTheServerLacks_WhenTheWholeSeriesIsAsked()
    {
        AddShow();
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10));
        await _bed.SaveAsync();

        var dto = await AskAsync(new MediaRequestOptions { WholeSeries = true });

        dto.WholeSeries.Should().BeTrue();
        dto.Seasons.Should().Equal([2, 3], "season 1 is on the server and the specials are never asked");
    }

    [Test]
    public async Task Create_ShouldLetAnotherAccountAskOtherSeasons_WhenASeasonIsAlreadyAsked()
    {
        AddShow();
        var other = _bed.Catalog.AddOtherUser();
        var first = _bed.AddRequest(MediaType.Serie, Show, userId: other);
        first.Seasons = "2";
        await _bed.SaveAsync();

        var dto = await AskAsync(Seasons(2, 3));

        dto.Seasons.Should().Equal([3], "the season someone else asked for is left out, not refused");
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Create_ShouldRefuseAsAlreadyRequested_WhenEveryTickedSeasonIsAsked()
    {
        AddShow();
        var first = _bed.AddRequest(MediaType.Serie, Show, userId: _bed.Catalog.AddOtherUser());
        first.Seasons = "2,3";
        await _bed.SaveAsync();

        var act = () => AskAsync(Seasons(2, 3));

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyRequested);
    }

    [Test]
    public async Task Create_ShouldRefuseAsAlreadyRequested_WhenAnOldRequestAsksTheWholeSeries()
    {
        AddShow();
        _bed.AddRequest(MediaType.Serie, Show, userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => AskAsync(Seasons(1));

        (await act.Should().ThrowAsync<UnprocessableEntityException>("a request made before seasons stands for the whole series"))
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyRequested);
    }

    [Test]
    public async Task Create_ShouldRefuseAsAlreadyInCatalog_WhenEveryTickedSeasonIsOnTheServer()
    {
        AddShow();
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10), (2, 4));
        await _bed.SaveAsync();

        var act = () => AskAsync(Seasons(1, 2));

        (await act.Should().ThrowAsync<UnprocessableEntityException>("a season the server has in part is on the server"))
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyInCatalog);
    }

    [Test]
    public async Task Create_ShouldHandSonarrOnlyTheAskedSeasons()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        var sonarr = AddSonarr();
        AddShow();

        await AskAsync(Seasons(2));

        await sonarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.TvdbId == TvdbId && t.Seasons != null && t.Seasons.SequenceEqual(new[] { 2 })),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldHandSonarrTheWholeSeries_WhenTheWholeSeriesIsAsked()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        var sonarr = AddSonarr();
        AddShow();

        await AskAsync(new MediaRequestOptions { WholeSeries = true });

        await sonarr.Received(1).SubmitAsync(Arg.Is<FulfillmentTarget>(t => t.Seasons == null), Arg.Any<CancellationToken>());
    }

    // ---- Validation --------------------------------------------------------------------

    [TestCase(new int[] { 0 }, false)]
    [TestCase(new int[] { 501 }, false)]
    [TestCase(new int[] { 1, 500 }, true)]
    public void Validator_ShouldKeepSeasonsInRange(int[] seasons, bool valid)
    {
        var result = new CreateMediaRequestCommandValidator()
            .Validate(new CreateMediaRequestCommand(MediaType.Serie, Show, new MediaRequestOptions { Seasons = [.. seasons] }));

        result.IsValid.Should().Be(valid);
    }

    [Test]
    public void Validator_ShouldRefuseSeasonsAndFollows_ForAMovie()
    {
        var validator = new CreateMediaRequestCommandValidator();

        validator.Validate(new CreateMediaRequestCommand(MediaType.Movie, "603", Seasons(1))).IsValid.Should().BeFalse();
        validator.Validate(new CreateMediaRequestCommand(MediaType.Movie, "603", new MediaRequestOptions { FollowWhileWatching = true }))
            .IsValid.Should().BeFalse();
        validator.Validate(new CreateMediaRequestCommand(MediaType.Serie, Show, new MediaRequestOptions { Seasons = [.. Enumerable.Range(1, 101)] }))
            .IsValid.Should().BeFalse();
    }

    // ---- Quota -------------------------------------------------------------------------

    [Test]
    public async Task Create_ShouldRefuseAsQuotaExceeded_WhenTheSeasonsAreMoreThanTheQuotaLeft()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 2 };
        AddShow();

        var act = () => AskAsync(new MediaRequestOptions { WholeSeries = true });

        (await act.Should().ThrowAsync<UnprocessableEntityException>("the whole series costs its three seasons"))
            .WithMessage(CreateMediaRequestCommandHandler.QuotaExceeded);
        (await AskAsync(Seasons(1, 2))).Seasons.Should().Equal(1, 2);
    }

    [Test]
    public async Task GetRemaining_ShouldCountSeasons_AndAnOldRequestAsOne()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 10 };
        _bed.AddRequest(MediaType.Serie, "1").Seasons = "1,2,3";
        _bed.AddRequest(MediaType.Serie, "2");
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        var remaining = await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, access);

        remaining.Should().Be(6);
    }

    [Test]
    public async Task GetRemaining_ShouldLeaveOutTheSeasonsAFollowAsked()
    {
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 3 };
        var fromFollow = _bed.AddRequest(MediaType.Serie, "1", MediaRequestStatus.Approved);
        fromFollow.Seasons = "4,5";
        fromFollow.FromFollow = true;
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, access)).Should().Be(3);
    }

    // ---- Rights ------------------------------------------------------------------------

    [Test]
    public async Task Create_ShouldRefuseTheWholeSeries_WhenTheAccountMayOnlyAskSeasons()
    {
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { SerieRights = [MediaRequestRights.SerieSeason] });
        AddShow();

        var whole = () => AskAsync(new MediaRequestOptions { WholeSeries = true });

        (await whole.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedWholeSerie);
        (await AskAsync(Seasons(1))).Seasons.Should().Equal(1);
    }

    [Test]
    public async Task Create_ShouldRefuseAFollow_WhenTheServerGivesNoFollowRight()
    {
        _bed.Settings = _bed.Settings with
        {
            DefaultRequestRights = new MediaRequestRightsDto { Series = [MediaRequestRights.SerieSeason, MediaRequestRights.SerieWhole] }
        };
        AddShow();

        var act = () => AskAsync(new MediaRequestOptions { Seasons = [1], FollowWhileWatching = true });

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedFollow);
    }

    [Test]
    public void Rights_ShouldOpenEveryRightOfTheSeriesFamily_ByDefault()
    {
        new MediaRequestRightsDto().Series.Should().BeEquivalentTo(MediaRequestRights.Series);
        MediaRequestRights.Required(MediaType.Serie).Should().Equal(MediaRequestRights.SerieWhole);
        MediaRequestRights.Required(MediaType.Serie, new MediaRequestOptions { Seasons = [2], FollowUpcomingSeasons = true })
            .Should().Equal(MediaRequestRights.SerieSeason, MediaRequestRights.SerieUpcoming);
        MediaRequestRights.AllowsAny(MediaType.Serie, [MediaRequestRights.SerieWatching]).Should().BeTrue();
        MediaRequestRights.AllowsAny(MediaType.Serie, []).Should().BeFalse();
    }

    // ---- Follows started with a request ------------------------------------------------

    [Test]
    public async Task Create_ShouldKeepTheFollowsWaiting_UntilTheRequestIsApproved()
    {
        AddShow();

        var dto = await AskAsync(new MediaRequestOptions { Seasons = [1], FollowWhileWatching = true });

        var follows = await _bed.Context.SerieFollows.ToListAsync();
        follows.Should().ContainSingle().And.OnlyContain(f => !f.IsActive && f.RequestId == dto.Id && f.UserId == _bed.UserId);

        var request = await _bed.Context.MediaRequests.SingleAsync();
        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.SaveAsync();

        (await _bed.Context.SerieFollows.ToListAsync()).Should().OnlyContain(f => f.IsActive && f.ActivatedAt != null);
    }

    [Test]
    public async Task Decline_ShouldDropTheFollowsTheRequestStarted()
    {
        AddShow();
        await AskAsync(new MediaRequestOptions { Seasons = [1], FollowUpcomingSeasons = true });
        var request = await _bed.Context.MediaRequests.SingleAsync();

        await _bed.Processor.DeclineAsync(request, _bed.UserId, "no");
        await _bed.SaveAsync();

        (await _bed.Context.SerieFollows.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldStartTheFollowsAtOnce_WhenRequestsAreApprovedAutomatically()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        AddShow();

        await AskAsync(new MediaRequestOptions { Seasons = [1], FollowUpcomingSeasons = true });

        (await _bed.Context.SerieFollows.SingleAsync()).IsActive.Should().BeTrue();
    }

    [Test]
    public async Task Create_ShouldNotStartAFollowTwice_WhenTheSeriesHasOneOfThatKind()
    {
        AddShow();
        var other = _bed.Catalog.AddOtherUser();
        _bed.Context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = other,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = Show,
            Title = "Glass Orchard"
        });
        await _bed.SaveAsync();

        await AskAsync(new MediaRequestOptions { Seasons = [1], FollowUpcomingSeasons = true });

        var follows = await _bed.Context.SerieFollows.ToListAsync();
        follows.Should().ContainSingle();
        follows.Single(f => f.Kind == SerieFollowKind.Upcoming).UserId.Should().Be(other, "a follow belongs to the series and keeps its author");
    }

    // ---- Following as it is watched ----------------------------------------------------

    [Test]
    public async Task Create_ShouldAskTheFirstMissingSeason_WhenTheRequestOnlyFollowsAsItIsWatched()
    {
        AddShow();
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10));
        await _bed.SaveAsync();
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { SerieRights = [MediaRequestRights.SerieWatching] });

        var dto = await AskAsync(new MediaRequestOptions { FollowWhileWatching = true });

        dto.Seasons.Should().Equal([2], "season 1 is on the server: the follow starts from the first one it lacks");
        dto.WholeSeries.Should().BeFalse();
        var follow = await _bed.Context.SerieFollows.SingleAsync();
        follow.Kind.Should().Be(SerieFollowKind.Watching);
        follow.RequestId.Should().Be(dto.Id);
        follow.IsActive.Should().BeFalse("it starts when the request is accepted");
    }

    [Test]
    public async Task Create_ShouldAskSeasonOne_WhenASeriesOutsideTheCatalogIsFollowedAsItIsWatched()
    {
        AddShow();

        var dto = await AskAsync(new MediaRequestOptions { FollowWhileWatching = true });

        dto.Seasons.Should().Equal(1);
    }

    [Test]
    public async Task Create_ShouldCountTheFirstSeasonInTheQuota_WhenTheRequestOnlyFollowsAsItIsWatched()
    {
        AddShow();
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 2 };
        await AskAsync(new MediaRequestOptions { FollowWhileWatching = true });
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, access)).Should().Be(1, "the first season counts one");
    }

    [Test]
    public async Task Create_ShouldRefuseAsQuotaExceeded_WhenNoSeasonIsLeftForTheFirstOne()
    {
        AddShow();
        _bed.Settings = _bed.Settings with { SerieQuotaLimit = 1 };
        var used = _bed.AddRequest(MediaType.Serie, "900");
        used.Seasons = "1";
        await _bed.SaveAsync();

        var act = () => AskAsync(new MediaRequestOptions { FollowWhileWatching = true });

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(CreateMediaRequestCommandHandler.QuotaExceeded);
    }

    [Test]
    public async Task Create_ShouldRefuseAsAlreadyInCatalog_WhenTheServerHasEverySeasonToStartFrom()
    {
        AddShow();
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10), (2, 10), (3, 10));
        await _bed.SaveAsync();

        var act = () => AskAsync(new MediaRequestOptions { FollowWhileWatching = true });

        (await act.Should().ThrowAsync<UnprocessableEntityException>("the follow alone is started without a request"))
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyInCatalog);
    }

    [Test]
    public async Task Approve_ShouldStartTheFollow_AndKeepTheFirstSeasonAsked()
    {
        var sonarr = AddSonarr();
        AddShow();
        await AskAsync(new MediaRequestOptions { FollowWhileWatching = true });
        var request = await _bed.Context.MediaRequests.SingleAsync();

        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.Processor.SubmitAsync(request);
        await _bed.SaveAsync();

        (await _bed.Context.SerieFollows.SingleAsync()).IsActive.Should().BeTrue();
        await sonarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.Seasons != null && t.Seasons.SequenceEqual(new[] { 1 })), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Required_ShouldAskOnlyTheWatchingRight_ForAFollowAsItIsWatchedAlone()
    {
        MediaRequestRights.Required(MediaType.Serie, new MediaRequestOptions { FollowWhileWatching = true })
            .Should().Equal(MediaRequestRights.SerieWatching);
        MediaRequestRights.Required(MediaType.Serie, new MediaRequestOptions { Seasons = [2], FollowWhileWatching = true })
            .Should().Equal(MediaRequestRights.SerieSeason, MediaRequestRights.SerieWatching);
    }

    [TestCase(true, false, true, false)]
    [TestCase(false, true, true, false)]
    [TestCase(true, true, false, true)]
    [TestCase(false, false, true, true)]
    public void Validator_ShouldKeepTheWaysOfFollowingApart(bool whole, bool upcoming, bool watching, bool valid)
    {
        var options = new MediaRequestOptions { WholeSeries = whole, FollowUpcomingSeasons = upcoming, FollowWhileWatching = watching };

        new CreateMediaRequestCommandValidator().Validate(new CreateMediaRequestCommand(MediaType.Serie, Show, options))
            .IsValid.Should().Be(valid);
    }

    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    public void FollowValidator_ShouldStartOneWayOfFollowing(bool upcoming, bool watching, bool valid) =>
        new FollowSerieCommandValidator()
            .Validate(new FollowSerieCommand(Show, new SerieFollowRequest { FollowUpcomingSeasons = upcoming, FollowWhileWatching = watching }))
            .IsValid.Should().Be(valid);

    // ---- Availability ------------------------------------------------------------------

    [Test]
    public async Task Availability_ShouldCloseASeasonRequest_OnlyWhenEveryAskedSeasonIsOnTheServer()
    {
        AddShow();
        var request = _bed.AddRequest(MediaType.Serie, Show, MediaRequestStatus.Approved);
        request.Seasons = "1,2";
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10));
        await _bed.SaveAsync();

        (await _bed.Availability.CloseArrivedAsync()).Should().BeEmpty("season 2 is not there yet");
        (await _bed.Context.MediaRequests.SingleAsync()).Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Availability_ShouldCloseASeasonRequest_WhenEveryAskedSeasonArrived()
    {
        AddShow();
        var request = _bed.AddRequest(MediaType.Serie, Show, MediaRequestStatus.Approved);
        request.Seasons = "2";
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10), (2, 1));
        await _bed.SaveAsync();

        var closed = await _bed.Availability.CloseArrivedAsync();

        closed.Should().ContainSingle().Which.Status.Should().Be(MediaRequestStatus.Available);
    }

    // ---- The page of the series --------------------------------------------------------

    [Test]
    public async Task GetExternalTitle_ShouldGiveEachSeasonItsState()
    {
        AddShow();
        _bed.AddCatalogSerie("Glass Orchard", Show, (1, 10), (2, 3));
        _bed.AddRequest(MediaType.Serie, Show, userId: _bed.Catalog.AddOtherUser()).Seasons = "3";
        await _bed.SaveAsync();
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var title = await handler.Handle(new GetExternalTitleQuery(MediaType.Serie, Show), CancellationToken.None);

        title.Seasons.Select(s => (s.Number, s.State)).Should().Equal(
            (1, ExternalSeasonState.Present), (2, ExternalSeasonState.Partial), (3, ExternalSeasonState.Requested));
        title.Seasons.Single(s => s.Number == 2).AvailableEpisodeCount.Should().Be(3);
        title.CanRequest.Should().BeTrue("the follows are still free");
    }

    [Test]
    public void Build_ShouldLeaveTheSpecialsOut_AndCallASeasonAnOldRequestCoversRequested()
    {
        var legacy = new MediaRequest
        {
            UserId = Guid.NewGuid(),
            MediaType = MediaType.Serie,
            ProviderName = "tmdb",
            ExternalId = Show,
            Title = "Glass Orchard",
            Status = MediaRequestStatus.Pending
        };

        var seasons = SerieSeasonService.Build(
            [new ExternalSeason(0, "Specials", 2, null, null), new ExternalSeason(1, "S1", 8, new DateOnly(2020, 1, 1), null)],
            new Dictionary<int, int>(),
            [legacy]);

        seasons.Should().ContainSingle().Which.Should().Match<ExternalSeasonDto>(s =>
            s.Number == 1 && s.State == ExternalSeasonState.Requested && s.Year == 2020 && !s.CanRequest);
    }

    [Test]
    public async Task Create_ShouldStillAskTheWholeSeries_WhenTheProviderListsNoSeason()
    {
        _bed.AddTitle(MediaType.Serie, "77", "No Seasons", tvdbId: "1");

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Serie, "77"), CancellationToken.None);

        dto.WholeSeries.Should().BeTrue();
        dto.Seasons.Should().BeEmpty();
    }
}
