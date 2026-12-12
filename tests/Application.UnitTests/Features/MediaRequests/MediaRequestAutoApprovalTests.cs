using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;
using K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The auto-approval right of each kind (server default, account override, where it is read), and requests starting from Discover only.</summary>
[TestFixture]
public class MediaRequestAutoApprovalTests
{
    private DiscoveryTestBed _bed = null!;
    private MediaRequestEventPublisher _events = null!;
    private Guid _author;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _events = new MediaRequestEventPublisher(_bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        _author = _bed.Catalog.AddOtherUser();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private CreateMediaRequestCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);

    private JoinMediaRequestCommandHandler Join() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Quota, _bed.Policy, new MediaRequestVoices(_bed.Context), _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.Time, _bed.Names);

    private FollowSerieCommandHandler Follow() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Policy, _bed.SerieFollows, _bed.Gate);

    private Task GiveAsync(params string[] rights) =>
        _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { AutoApprovalRights = [.. rights] });

    private async Task<MediaRequest> AddPendingMovieAsync()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _author);
        request.AddRequester(_author, request.RequestedAt);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();
        return request;
    }

    [Test]
    public void DefaultAutoApproval_ShouldBeEmptyByDefault_AndKeepKnownRightsOnly()
    {
        new DiscoverySettingsDto().DefaultAutoApproval().Should().BeEmpty();
        new DiscoverySettingsDto { DefaultRequestRights = new() { AutoApproval = ["nope", MediaRequestRights.SerieAuto] } }
            .DefaultAutoApproval().Should().Equal(MediaRequestRights.SerieAuto);
    }

    [Test]
    public async Task Create_ShouldApprove_WhenTheAccountHoldsTheRightOfTheKind()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await GiveAsync(MediaRequestRights.MovieAuto);

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        (await _bed.Context.MediaRequests.AsNoTracking().SingleAsync()).Approval.Should().Be(MediaRequestApproval.AutoApproval);
    }

    [Test]
    public async Task Create_ShouldWaitForAnAdministrator_WhenTheMovieIsASpecialTheAccountMayNotOpen()
    {
        // The movie is on the server among the specials of a series the account has no access
        // to: an administrator decides whether to open the series to it or to bring the movie.
        _bed.AddTitle(MediaType.Movie, "810693", "Jujutsu Kaisen 0");
        var (_, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2));
        _bed.MakeSpecialMovie(episodes[0][1], "810693");
        _bed.Context.UserMediaExclusions.Add(
            new K7.Server.Domain.Entities.Users.UserMediaExclusion { UserId = _bed.UserId, MediaId = episodes[0][1], IsAdminExcluded = true });
        await _bed.SaveAsync();
        await GiveAsync(MediaRequestRights.MovieAuto);

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "810693"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheMovieIsASpecialTheAccountMayOpen()
    {
        _bed.AddTitle(MediaType.Movie, "810693", "Jujutsu Kaisen 0");
        var (_, episodes) = _bed.AddCatalogSerie("Jujutsu Kaisen", "95479", (0, 2));
        _bed.MakeSpecialMovie(episodes[0][1], "810693");
        await _bed.SaveAsync();

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "810693"), CancellationToken.None);

        await act.Should().ThrowAsync<UnprocessableEntityException>();
    }

    [Test]
    public async Task Create_ShouldWait_WhenTheRightCoversAnotherKindOnly()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [MediaRequestRights.SerieAuto] } };

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Create_ShouldWait_WhenTheAccountLostTheRightTheServerGives()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        await GiveAsync();

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending, "the account override wins over the server default");
    }

    [Test]
    public async Task Create_ShouldWait_ForATitleAnAdministratorDeclinedBefore_EvenWithTheRight()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var refused = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined, _author);
        refused.DecidedByUserId = _author;
        await _bed.SaveAsync();
        await GiveAsync(MediaRequestRights.MovieAuto);

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending, "the decline of an administrator holds");
    }

    [Test]
    public async Task Create_ShouldApprove_ATitleAnAdministratorDeclinedBefore_WhenAnAdministratorAsks()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var refused = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined, _author);
        refused.DecidedByUserId = _author;
        await _bed.SaveAsync();
        _bed.SetRole(K7.Server.Domain.Constants.Roles.Administrator);

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Create_ShouldStillApprove_AnotherTitle_OrAnotherKind_ThanTheOneDeclined()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddTitle(MediaType.Serie, "10", "Dune: Prophecy");
        var refused = _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Declined, _author);
        refused.DecidedByUserId = _author;
        await _bed.SaveAsync();
        await GiveAsync(MediaRequestRights.MovieAuto, MediaRequestRights.SerieAuto);

        (await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None)).Status
            .Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Create_ShouldWait_ForASeasonAnAdministratorDeclined_AndApproveAnotherSeason()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 10, null), (2, 10, null), (3, 10, null));
        var refused = _bed.AddRequest(MediaType.Serie, "1399", MediaRequestStatus.Declined, _author);
        refused.Seasons = MediaRequest.FormatSeasons([2]);
        refused.DecidedByUserId = _author;
        await _bed.SaveAsync();
        await GiveAsync(MediaRequestRights.SerieAuto);

        var other = await Create().Handle(
            new CreateMediaRequestCommand(MediaType.Serie, "1399", new MediaRequestOptions { Seasons = [3] }), CancellationToken.None);
        var declined = await Create().Handle(
            new CreateMediaRequestCommand(MediaType.Serie, "1399", new MediaRequestOptions { Seasons = [1, 2] }), CancellationToken.None);

        other.Status.Should().Be(MediaRequestStatus.Approved, "season 3 was never refused");
        declined.Status.Should().Be(MediaRequestStatus.Pending, "season 2 was refused");
    }

    [Test]
    public async Task Join_ShouldApproveByVoice_WhenTheAccountHoldsTheRightOfTheKind()
    {
        var request = await AddPendingMovieAsync();
        await GiveAsync(MediaRequestRights.MovieAuto);

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync();
        saved.Approval.Should().Be(MediaRequestApproval.Voice);
        saved.DecidedByUserId.Should().Be(_bed.UserId);
    }

    [Test]
    public async Task Join_ShouldKeepTheRequestPending_WhenTheRightCoversAnotherKind()
    {
        var request = await AddPendingMovieAsync();
        await GiveAsync(MediaRequestRights.MusicAuto, MediaRequestRights.SerieAuto);

        var dto = await Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task FollowSerie_ShouldStartAtOnce_WithTheRightOfSeries()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 10, null));
        await GiveAsync(MediaRequestRights.SerieAuto);

        var follows = await Follow().Handle(
            new FollowSerieCommand("1399", new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        follows.Should().ContainSingle().Which.IsActive.Should().BeTrue();
    }

    [Test]
    public async Task FollowSerie_ShouldWait_WithTheRightOfMoviesOnly()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 10, null));
        await GiveAsync(MediaRequestRights.MovieAuto);

        var follows = await Follow().Handle(
            new FollowSerieCommand("1399", new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        follows.Should().ContainSingle().Which.IsActive.Should().BeFalse();
    }

    [Test]
    public void Validators_ShouldRefuseAnUnknownAutoApprovalRight()
    {
        new UpdateUserMediaRequestPolicyCommandValidator()
            .Validate(new UpdateUserMediaRequestPolicyCommand(Guid.NewGuid(), new UserMediaRequestPolicyDto { AutoApprovalRights = ["movie.request"] }))
            .IsValid.Should().BeFalse();
        new UpdateDiscoverySettingsCommandValidator()
            .Validate(new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto { DefaultRequestRights = new() { AutoApproval = ["nope"] } }))
            .IsValid.Should().BeFalse();
    }

    // ---- Requests start from Discover --------------------------------------------------

    [Test]
    public async Task Create_ShouldRefuse_WhenDiscoverIsOffForTheKind()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { MovieDiscoverEnabled = false };

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldStillWork_WhenDiscoverIsOffForAnotherKind()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Join_ShouldRefuse_WhenDiscoverIsOffForTheKind()
    {
        var request = await AddPendingMovieAsync();
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task FollowSerie_ShouldRefuse_WhenDiscoverIsOffForSeries()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 10, null));
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        var act = () => Follow().Handle(
            new FollowSerieCommand("1399", new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Create_ShouldAskTheMissingSeasons_OfASeriesOfTheCatalog_WhenDiscoverIsOff()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        _bed.AddCatalogSerie("Glass Orchard", "1399", (1, 2));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };

        var dto = await Create().Handle(
            new CreateMediaRequestCommand(MediaType.Serie, "1399", new MediaRequestOptions { Seasons = [2] }), CancellationToken.None);

        dto.Seasons.Should().Equal(2);
    }

    [Test]
    public async Task Create_ShouldRefuse_ASeriesOutsideTheCatalog_WhenDiscoverIsOffForSeries()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 2, null));
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.Serie, "1399"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Create_ShouldRefuse_ASeriesOfTheCatalog_WhenRequestsOfSeriesAreOff()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        _bed.AddCatalogSerie("Glass Orchard", "1399", (1, 2));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { SerieRequestsEnabled = false, SerieDiscoverEnabled = false };

        var act = () => Create().Handle(
            new CreateMediaRequestCommand(MediaType.Serie, "1399", new MediaRequestOptions { Seasons = [2] }), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }
}
