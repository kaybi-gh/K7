using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;
using K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Each cause of a refused request gives its own code, so the member reads why.</summary>
[TestFixture]
public class MediaRequestRefusalCodesTests
{
    private DiscoveryTestBed _bed = null!;
    private MediaRequestEventPublisher _events = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _events = new MediaRequestEventPublisher(_bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private CreateMediaRequestCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);

    private JoinMediaRequestCommandHandler Join() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Quota, _bed.Policy, new MediaRequestVoices(_bed.Context), _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.Time, _bed.Names);

    private FollowSerieCommandHandler Follow() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Policy, _bed.SerieFollows, _bed.Gate);

    private async Task<string?> ForbiddenCodeAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<ForbiddenAccessException>()).Which.Code;

    private Task<string?> CreateMovieAsync() =>
        ForbiddenCodeAsync(() => Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None));

    [Test]
    public async Task Create_ShouldSayRequestsAreOff_WhenTheServerTurnedThemOff()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { MovieRequestsEnabled = false };

        (await CreateMovieAsync()).Should().Be(MediaRequestErrorCodes.RequestsOff);
    }

    [Test]
    public async Task Create_ShouldSayRequestsAreOff_WhenTheCapabilityIsTaken()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Context.UserCapabilityOverrides.Add(new UserCapabilityOverride
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Capability = Capability.CanRequestMedia,
            Enabled = false
        });
        await _bed.SaveAsync();

        (await CreateMovieAsync()).Should().Be(MediaRequestErrorCodes.RequestsOff);
    }

    [Test]
    public async Task Create_ShouldSayDiscoverIsOff_WhenTheServerDoesNotSuggestTheKind()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.Settings = _bed.Settings with { MovieDiscoverEnabled = false };

        (await CreateMovieAsync()).Should().Be(MediaRequestErrorCodes.DiscoverOff);
    }

    [Test]
    public async Task Create_ShouldSayDiscoverIsOff_WhenTheKindIsHiddenFromTheAccount()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { DiscoverRights = [MediaRequestRights.SerieDiscover] });

        (await CreateMovieAsync()).Should().Be(MediaRequestErrorCodes.DiscoverOff);
    }

    [Test]
    public async Task Create_ShouldSayTheTitleIsRestricted_WhenItIsAboveTheAgeOfTheViewer()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Horror", contentRating: "R");
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        await _bed.SaveAsync();

        (await CreateMovieAsync()).Should().Be(MediaRequestErrorCodes.Restricted);
    }

    [Test]
    public async Task Create_ShouldSayTheKindIsNotAllowed_WhenTheAccountMayNotAskForMovies()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { MovieRights = [] });

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.NotAllowed);
    }

    [Test]
    public async Task Join_ShouldSayRequestsAreOff()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var author = _bed.Catalog.AddOtherUser();
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: author);
        request.AddRequester(author, request.RequestedAt);
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };

        (await ForbiddenCodeAsync(() => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None)))
            .Should().Be(MediaRequestErrorCodes.RequestsOff);
    }

    [Test]
    public async Task Follow_ShouldSayDiscoverIsOff_ForASeriesOutsideTheCatalog()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 10, null));
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        (await ForbiddenCodeAsync(() => Follow().Handle(
                new FollowSerieCommand("1399", new SerieFollowRequest { FollowUpcomingSeasons = true }), CancellationToken.None)))
            .Should().Be(MediaRequestErrorCodes.DiscoverOff);
    }

    [TestCase(MediaRequestRights.MovieRequest, MediaRequestErrorCodes.NotAllowed)]
    [TestCase(MediaRequestRights.MusicAlbum, MediaRequestErrorCodes.NotAllowed)]
    [TestCase(MediaRequestRights.MusicDiscography, MediaRequestErrorCodes.NotAllowed)]
    [TestCase(MediaRequestRights.SerieSeason, MediaRequestErrorCodes.NotAllowed)]
    [TestCase(MediaRequestRights.SerieWhole, MediaRequestErrorCodes.NotAllowedWholeSerie)]
    [TestCase(MediaRequestRights.SerieUpcoming, MediaRequestErrorCodes.NotAllowedFollow)]
    [TestCase(MediaRequestRights.SerieWatching, MediaRequestErrorCodes.NotAllowedFollow)]
    [TestCase(MediaRequestRights.MusicFollow, MediaRequestErrorCodes.NotAllowedFollow)]
    [TestCase(MediaRequestRights.ProfileChoice, MediaRequestErrorCodes.NotAllowedProfile)]
    public void NotAllowedFor_ShouldNameWhatTheAccountMisses(string right, string code) =>
        MediaRequestErrorCodes.NotAllowedFor(right).Should().Be(code);
}
