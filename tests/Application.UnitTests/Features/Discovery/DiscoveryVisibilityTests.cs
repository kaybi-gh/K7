using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryVisibility;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>
/// What an account chooses to see of Discover, within what it may see: the page itself and its
/// kinds. An administrator may see every kind and starts on those the server suggests.
/// </summary>
[TestFixture]
public class DiscoveryVisibilityTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task ChooseAsync(bool hidden = false, params string[]? hiddenKinds) =>
        _bed.Preferences.SetVisibilityAsync(_bed.UserId, new DiscoveryVisibilityDto { Hidden = hidden, HiddenKinds = hiddenKinds?.ToList() });

    private Task GiveAsync(params string[] rights) =>
        _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { DiscoverRights = [.. rights] });

    [Test]
    public async Task GetAsync_ShouldHideDiscover_WhenTheAccountHidesThePage()
    {
        await ChooseAsync(hidden: true, hiddenKinds: null);

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeFalse();
        access.DiscoverAllowed.Should().BeTrue("the settings still offer to show it again");
        access.CanDiscover(MediaType.Movie).Should().BeFalse();
        access.CanStartRequest(MediaType.Movie).Should().BeFalse();
        access.CanCompleteSerie.Should().BeTrue("completing a series of the catalog does not depend on Discover");
    }

    [Test]
    public async Task GetAsync_ShouldHideTheKindsTheAccountHides()
    {
        await ChooseAsync(hiddenKinds: [MediaRequestRights.MusicDiscover]);

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.CanDiscover(MediaType.Movie).Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
        access.CanDiscover(MediaType.MusicArtist).Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldCloseDiscover_WhenEveryKindIsHidden()
    {
        await ChooseAsync(hiddenKinds: [.. MediaRequestRights.Discover]);

        (await _bed.Access.GetAsync()).Discover.Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldNotGiveAUserAKindItIsNotGiven()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        await ChooseAsync(hiddenKinds: []);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse("an account only narrows what it may see");
        access.AllowedDiscoverRights.Should().Equal(MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover);
    }

    [Test]
    public async Task GetAsync_ShouldShowAKindGivenLater_ToAnAccountThatHidOthers()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        await ChooseAsync(hiddenKinds: [MediaRequestRights.SerieDiscover]);
        await GiveAsync(MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanDiscover(MediaType.Serie).Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldFollowTheServer_ForAnAdministratorThatChoseNothing()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        _bed.SetRole(Roles.Administrator);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.Movie).Should().BeTrue();
        access.CanDiscover(MediaType.MusicAlbum).Should().BeFalse();
        access.AllowedDiscoverRights.Should().Equal(MediaRequestRights.Discover);
        access.DefaultDiscoverRights.Should().Equal(MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover);
    }

    [Test]
    public async Task GetAsync_ShouldGiveAnAdministratorAKindTheServerDoesNotSuggest_WhenItChoosesIt()
    {
        _bed.Settings = _bed.Settings with { MusicDiscoverEnabled = false };
        _bed.SetRole(Roles.Administrator);
        await ChooseAsync(hiddenKinds: []);

        var access = await _bed.Access.GetAsync();

        access.CanDiscover(MediaType.MusicAlbum).Should().BeTrue();
        access.CanStartRequest(MediaType.MusicAlbum).Should().BeTrue("an administrator asks for what it sees");
    }

    [Test]
    public async Task GetForAsync_ShouldIgnoreWhatTheAccountChoseToSee()
    {
        await ChooseAsync(hidden: true, hiddenKinds: null);

        var access = await _bed.Access.GetForAsync(_bed.UserId);

        access.Discover.Should().BeTrue("a background check acts on what the account may do");
    }

    [Test]
    public async Task Availability_ShouldGiveWhatTheSettingsOffer()
    {
        await GiveAsync(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);
        await ChooseAsync(hiddenKinds: [MediaRequestRights.MusicDiscover]);
        var handler = new GetDiscoveryAvailabilityQueryHandler(_bed.Access, _bed.CurrentUser, _bed.Policy, _bed.Quota);

        var availability = await handler.Handle(new GetDiscoveryAvailabilityQuery(), CancellationToken.None);

        availability.DiscoverAllowed.Should().BeTrue();
        availability.AllowedDiscoverKinds.Should().Equal(MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover);
        availability.DefaultDiscoverKinds.Should().Equal(availability.AllowedDiscoverKinds);
        availability.Visibility.HiddenKinds.Should().Equal(MediaRequestRights.MusicDiscover);
        availability.MusicDiscoverEnabled.Should().BeFalse();
        availability.MovieDiscoverEnabled.Should().BeTrue();
    }

    [Test]
    public async Task Availability_ShouldNotOfferDiscover_WhenTheServerKeepsItOff()
    {
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };
        var handler = new GetDiscoveryAvailabilityQueryHandler(_bed.Access, _bed.CurrentUser, _bed.Policy, _bed.Quota);

        var availability = await handler.Handle(new GetDiscoveryAvailabilityQuery(), CancellationToken.None);

        availability.DiscoverAllowed.Should().BeFalse();
        availability.AllowedDiscoverKinds.Should().BeEmpty();
    }

    [Test]
    public async Task SetVisibilityAsync_ShouldForgetAChoiceThatIsTheDefault()
    {
        await ChooseAsync(hiddenKinds: [MediaRequestRights.MusicDiscover]);
        await _bed.Preferences.SetVisibilityAsync(_bed.UserId, new DiscoveryVisibilityDto());

        (await _bed.UserSettings.GetAsync(_bed.UserId, K7.Server.Domain.Settings.UserSettingKeys.DiscoveryVisibility)).Should().BeNull();
    }

    [Test]
    public void Validator_ShouldRefuseAnUnknownKind()
    {
        var validator = new UpdateDiscoveryVisibilityCommandValidator();

        validator.Validate(new UpdateDiscoveryVisibilityCommand { Visibility = new() { HiddenKinds = ["book.discover"] } })
            .IsValid.Should().BeFalse();
        validator.Validate(new UpdateDiscoveryVisibilityCommand { Visibility = new() { HiddenKinds = [MediaRequestRights.MusicDiscover] } })
            .IsValid.Should().BeTrue();
    }

    // ---- The choice the settings build -------------------------------------------------

    private static readonly string[] _movieSerie = [MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover];

    [Test]
    public void WithShown_ShouldFollowTheDefault_WhenEveryKindIsShown()
    {
        var visibility = new DiscoveryVisibilityDto { HiddenKinds = [MediaRequestRights.SerieDiscover] }
            .WithShown(_movieSerie, _movieSerie, _movieSerie);

        visibility.HiddenKinds.Should().BeNull();
        visibility.IsDefault.Should().BeTrue();
    }

    [Test]
    public void WithShown_ShouldFollowTheServer_WhenAnAdministratorPicksWhatItSuggests()
    {
        var visibility = new DiscoveryVisibilityDto { HiddenKinds = [] }
            .WithShown(MediaRequestRights.Discover, _movieSerie, _movieSerie);

        visibility.HiddenKinds.Should().BeNull();
    }

    [Test]
    public void WithShown_ShouldKeepAKindHiddenWhileTheAccountMayNotSeeIt()
    {
        var visibility = new DiscoveryVisibilityDto { HiddenKinds = [MediaRequestRights.MusicDiscover] }
            .WithShown(_movieSerie, _movieSerie, [MediaRequestRights.MovieDiscover]);

        visibility.HiddenKinds.Should().Equal(MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover);
    }

    [Test]
    public void WithShown_ShouldKeepThePageSwitch()
    {
        new DiscoveryVisibilityDto { Hidden = true }
            .WithShown(_movieSerie, _movieSerie, [MediaRequestRights.MovieDiscover])
            .Hidden.Should().BeTrue();
    }
}
