using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>
/// The kinds of Discover an administrator gives one account: they narrow what the server
/// suggests, through <c>DiscoveryAccess.CanDiscover</c>, for every page that reads it.
/// </summary>
[TestFixture]
public class DiscoverKindsPerAccountTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task SeeAsync(params string[] rights) =>
        _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { DiscoverRights = [.. rights] });

    private CreateMediaRequestCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions,
            new MediaRequestEventPublisher(_bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance),
            _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);

    private GetExternalTitleQueryHandler Title() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

    // ---- The rule ----------------------------------------------------------------------

    [Test]
    public async Task GetAsync_ShouldSuggestEveryKindTheServerSuggests_ByDefault()
    {
        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.CanDiscover(MediaType.Movie).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanDiscover(MediaType.MusicArtist).Should().BeTrue();
    }

    [Test]
    public async Task GetAsync_ShouldHideTheKindsTheAccountDoesNotSee()
    {
        await SeeAsync(MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover);

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.CanDiscover(MediaType.Movie).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
        access.CanDiscover(MediaType.MusicArtist).Should().BeFalse("an artist follows the music");
    }

    [Test]
    public async Task GetAsync_ShouldGiveAKindTheServerDoesNotSuggest_ToTheAccountThatHasIt()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        await SeeAsync(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue("music is kept for the accounts that were given it");
        access.CanDiscover(MediaType.MusicArtist).Should().BeTrue();
        access.CanDiscover(MediaType.Movie).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeFalse("its own kinds replace those of the server");
    }

    [Test]
    public async Task GetAsync_ShouldNotGiveAKindTheServerDoesNotSuggest_ToAnAccountWithoutItsOwnKinds()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
        access.CanDiscover(MediaType.Movie).Should().BeTrue();
    }

    [Test]
    public async Task GetAsync_ShouldOpenDiscover_WhenTheServerSuggestsNoKindButTheAccountHasOne()
    {
        _bed.Settings = _bed.Settings with { MovieDiscoverEnabled = false, SerieDiscoverEnabled = false, MusicDiscoverEnabled = false };
        (await _bed.Access.GetAsync()).Discover.Should().BeFalse("the server suggests nothing");

        await SeeAsync(MediaRequestRights.MusicDiscover);
        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanDiscover(MediaType.Movie).Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldKeepDiscoverOff_WhenItsPageIsOffOnTheServer_WhateverTheKinds()
    {
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };
        await SeeAsync(MediaRequestRights.MusicDiscover);

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeFalse("the page is the switch of the server");
        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
    }

    [Test]
    public async Task SomebodySeesMusic_ShouldBeTrue_WhenOneAccountAloneWasGivenMusic()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        (await MusicDiscoveryWarmupService.SomebodySeesMusicAsync(_bed.Context, _bed.Settings)).Should().BeFalse("nobody sees music");

        await SeeAsync(MediaRequestRights.MovieDiscover);
        (await MusicDiscoveryWarmupService.SomebodySeesMusicAsync(_bed.Context, _bed.Settings)).Should().BeFalse("its kinds leave music out");

        await SeeAsync(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);
        (await MusicDiscoveryWarmupService.SomebodySeesMusicAsync(_bed.Context, _bed.Settings)).Should().BeTrue();
    }

    [Test]
    public async Task SomebodySeesMusic_ShouldFollowTheServer_WhenItSuggestsMusicOrHasDiscoverOff()
    {
        (await MusicDiscoveryWarmupService.SomebodySeesMusicAsync(_bed.Context, _bed.Settings)).Should().BeTrue("the server suggests music");

        await SeeAsync(MediaRequestRights.MusicDiscover);
        var off = _bed.Settings with { DiscoverEnabled = false };
        (await MusicDiscoveryWarmupService.SomebodySeesMusicAsync(_bed.Context, off)).Should().BeFalse("the page is off for everybody");
    }

    [Test]
    public async Task GetAsync_ShouldNotOpenTheRequestsOfAKind_WithItsDiscoverAlone()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false, MusicRequestsEnabled = false };
        await SeeAsync(MediaRequestRights.MusicDiscover);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanStartRequest(MediaType.MusicAlbum).Should().BeFalse("requests of music stay off on the server");
    }

    [Test]
    public async Task GetAsync_ShouldTurnDiscoverOff_WhenNoKindIsGiven()
    {
        await SeeAsync();

        (await _bed.Access.GetAsync()).Discover.Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldKeepDiscoverOff_WhenTheCapabilityIsTaken_WhateverTheKinds()
    {
        _bed.Context.UserCapabilityOverrides.Add(new UserCapabilityOverride
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Capability = Capability.CanDiscover,
            Enabled = false
        });
        await _bed.SaveAsync();
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeFalse();
        access.CanDiscover(MediaType.Movie).Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldGiveEveryKind_ToAnAdministrator()
    {
        await SeeAsync(MediaRequestRights.MovieDiscover);
        _bed.SetRole(Roles.Administrator);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeTrue();
    }

    [Test]
    public async Task GetForAsync_ShouldReadTheKindsOfThatAccount()
    {
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var access = await _bed.Access.GetForAsync(_bed.UserId);

        access.CanDiscover(MediaType.Serie).Should().BeFalse();
        access.CanStartRequest(MediaType.Serie).Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldKeepCompletingASeriesOfTheCatalog_WhenSeriesAreHidden()
    {
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var access = await _bed.Access.GetAsync();

        access.CanStartRequest(MediaType.Serie).Should().BeFalse();
        access.CanCompleteSerie.Should().BeTrue("asking for the missing seasons is an action of the catalog");
    }

    // ---- What reads it -----------------------------------------------------------------

    [Test]
    public async Task Availability_ShouldListOnlyTheKindsTheAccountSees()
    {
        await SeeAsync(MediaRequestRights.SerieDiscover);

        var availability = await new GetDiscoveryAvailabilityQueryHandler(_bed.Access, _bed.CurrentUser, _bed.Policy, _bed.Quota)
            .Handle(new GetDiscoveryAvailabilityQuery(), CancellationToken.None);

        availability.DiscoverEnabled.Should().BeTrue();
        availability.MovieDiscoverEnabled.Should().BeFalse();
        availability.SerieDiscoverEnabled.Should().BeTrue();
        availability.MusicDiscoverEnabled.Should().BeFalse();
    }

    [Test]
    public async Task Availability_ShouldSayDiscoverIsOff_WhenTheAccountHasNoKindLeft()
    {
        await SeeAsync();

        var availability = await new GetDiscoveryAvailabilityQueryHandler(_bed.Access, _bed.CurrentUser, _bed.Policy, _bed.Quota)
            .Handle(new GetDiscoveryAvailabilityQuery(), CancellationToken.None);

        availability.DiscoverEnabled.Should().BeFalse();
        availability.Discovers(MediaType.Movie).Should().BeFalse();
    }

    [Test]
    public async Task TitlePage_ShouldRefuse_AKindTheAccountDoesNotSee()
    {
        _bed.AddTitle(MediaType.Serie, "12", "Severance");
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var serie = () => Title().Handle(new GetExternalTitleQuery(MediaType.Serie, "12"), CancellationToken.None);
        var movie = await Title().Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        await serie.Should().ThrowAsync<ForbiddenAccessException>();
        movie.Title.Should().Be("Dune");
    }

    [Test]
    public async Task Search_ShouldOnlySearchTheKindsTheAccountSees()
    {
        var dune = _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var serie = _bed.AddTitle(MediaType.Serie, "12", "Dune: Prophecy");
        _bed.Provider.SearchAsync("dune", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([dune, serie]);
        await SeeAsync(MediaRequestRights.SerieDiscover);
        var handler = new SearchExternalTitlesQueryHandler(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);

        var results = await handler.Handle(new SearchExternalTitlesQuery("dune"), CancellationToken.None);

        results.Should().OnlyContain(result => result.MediaType == MediaType.Serie);
    }

    [Test]
    public async Task CreateRequest_ShouldRefuse_ATitleOfAKindTheAccountDoesNotSee()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await SeeAsync(MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover);

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task CreateRequest_ShouldWork_ForAKindTheAccountSees()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var dto = await Create().Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task CreateRequest_ShouldAskTheMissingSeasons_OfASeriesOfTheCatalog_WhenSeriesAreHidden()
    {
        _bed.AddSerieTitle("1399", "Glass Orchard", "1", (1, 2, null), (2, 2, null));
        _bed.AddCatalogSerie("Glass Orchard", "1399", (1, 2));
        await _bed.SaveAsync();
        await SeeAsync(MediaRequestRights.MovieDiscover);

        var dto = await Create().Handle(
            new CreateMediaRequestCommand(MediaType.Serie, "1399", new MediaRequestOptions { Seasons = [2] }), CancellationToken.None);

        dto.Seasons.Should().Equal(2);
    }

    // ---- Where it is kept --------------------------------------------------------------

    [Test]
    public async Task Policy_ShouldKeepEveryKind_AsAChoiceOfTheAccount()
    {
        await SeeAsync(MediaRequestRights.MusicDiscover, MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover);

        var policy = await _bed.Policy.GetAsync(_bed.UserId);

        policy.DiscoverRights.Should().Equal(MediaRequestRights.Discover, "a server that suggests fewer kinds would not give them all");
        policy.IsDefault.Should().BeFalse();
    }

    [Test]
    public async Task Policy_ShouldKeepTheKindsInTheirOrder_AndDropUnknownOnes()
    {
        await SeeAsync(MediaRequestRights.MusicDiscover, "book.discover", MediaRequestRights.MovieDiscover);

        var policy = await _bed.Policy.GetAsync(_bed.UserId);

        policy.DiscoverRights.Should().Equal(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);
        policy.IsDefault.Should().BeFalse();
    }

    [Test]
    public void Validator_ShouldRefuseAnUnknownKindOfDiscover()
    {
        var validator = new UpdateUserMediaRequestPolicyCommandValidator();

        validator.Validate(new UpdateUserMediaRequestPolicyCommand(
            Guid.NewGuid(), new UserMediaRequestPolicyDto { DiscoverRights = ["book.discover"] })).IsValid.Should().BeFalse();
        validator.Validate(new UpdateUserMediaRequestPolicyCommand(
            Guid.NewGuid(), new UserMediaRequestPolicyDto { DiscoverRights = [MediaRequestRights.MusicDiscover] })).IsValid.Should().BeTrue();
    }

    [Test]
    public void SuggestedDiscoverRights_ShouldFollowTheSwitchesOfTheServer()
    {
        new DiscoverySettingsDto { DiscoverEnabled = true, SerieDiscoverEnabled = false }.SuggestedDiscoverRights()
            .Should().Equal(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);
        new DiscoverySettingsDto { DiscoverEnabled = false }.SuggestedDiscoverRights().Should().BeEmpty();
    }
}
