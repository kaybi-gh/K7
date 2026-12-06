using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Federation.Social;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

/// <summary>Who sees the taste profile of a user of the same server, on their profile page.</summary>
[TestFixture]
public class TasteProfileLocalVisibilityTests
{
    private RecommendationTestBed _bed = null!;
    private Guid _viewerId;
    private FederationPrivacySettingsDto _ownerPrivacy = null!;
    private FederationPrivacySettingsDto _viewerPrivacy = null!;
    private SocialUserProfileReader _reader = null!;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new RecommendationTestBed();
        _viewerId = _bed.AddOtherUser();
        foreach (var name in (string[])["One", "Two", "Three"])
            _bed.AddCompletedState(_bed.AddMovie(name, ["Heist"]));
        await _bed.SaveAsync();

        _ownerPrivacy = new FederationPrivacySettingsDto();
        _viewerPrivacy = new FederationPrivacySettingsDto();
        var privacyService = Substitute.For<IUserFederationPrivacyService>();
        privacyService.GetPrivacyAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns(_ => _ownerPrivacy);
        privacyService.GetPrivacyAsync(_viewerId, Arg.Any<CancellationToken>()).Returns(_ => _viewerPrivacy);

        // The evaluator is the real rule for scopes: here it only says yes to a server-wide share.
        var visibility = Substitute.For<IContentVisibilityEvaluator>();
        visibility.CanViewAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<FederationContentType>(), Arg.Any<VisibilityScope>(),
                Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<VisibilityScope>() == VisibilityScope.LocalServer);

        _reader = new SocialUserProfileReader(
            _bed.Context,
            Substitute.For<IPeerClient>(),
            Substitute.For<IFederationViewerAssertionService>(),
            privacyService,
            visibility,
            new SocialUserProfileVisibilityService(_bed.Context, privacyService, visibility),
            Substitute.For<IFederatedMediaResolver>(),
            Substitute.For<IFederationSocialConsumerService>(),
            Substitute.For<IIdentityService>(),
            new MediaAccessFilter(_bed.Context),
            _bed.TasteProfileService,
            Substitute.For<ISharedRetrospectiveProvider>());
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetLocalProfileAsync_ShouldShowTheOwnerTheirTaste_WhenTheyShareItWithNobody()
    {
        var profile = await _reader.GetLocalProfileAsync(_bed.UserId, _bed.UserId);

        profile!.TasteProfile.Should().NotBeNull();
        profile.TasteProfile!.Affinities.Should().Contain(a => a.DisplayName == "Heist" && a.EntityId != null);
        profile.TasteProfile.VideoSampleSize.Should().Be(3);
        profile.VisibleSections.TasteProfile.Should().BeTrue();
    }

    [Test]
    public async Task GetLocalProfileAsync_ShouldHideTheTaste_WhenTheOwnerDoesNotShareIt()
    {
        // The owner shares something else, so the profile itself can be opened.
        _ownerPrivacy.Share.PlaybackHistory = VisibilityScope.LocalServer;
        _viewerPrivacy.View.PlaybackHistory = VisibilityScope.LocalServer;
        _viewerPrivacy.View.TasteProfile = VisibilityScope.LocalServer;

        var profile = await _reader.GetLocalProfileAsync(_bed.UserId, _viewerId);

        profile.Should().NotBeNull();
        profile!.TasteProfile.Should().BeNull();
        profile.VisibleSections.TasteProfile.Should().BeFalse();
    }

    [Test]
    public async Task GetLocalProfileAsync_ShouldHideTheTaste_WhenTheViewerDoesNotWantToSeeTastes()
    {
        _ownerPrivacy.Share.PlaybackHistory = VisibilityScope.LocalServer;
        _ownerPrivacy.Share.TasteProfile = VisibilityScope.LocalServer;
        _viewerPrivacy.View.PlaybackHistory = VisibilityScope.LocalServer;

        var profile = await _reader.GetLocalProfileAsync(_bed.UserId, _viewerId);

        profile.Should().NotBeNull();
        profile!.TasteProfile.Should().BeNull();
        profile.VisibleSections.TasteProfile.Should().BeFalse();
    }

    [Test]
    public async Task GetLocalProfileAsync_ShouldShowTheTaste_WhenTheOwnerSharesItAndTheViewerWantsIt()
    {
        _ownerPrivacy.Share.TasteProfile = VisibilityScope.LocalServer;
        _viewerPrivacy.View.TasteProfile = VisibilityScope.LocalServer;

        var profile = await _reader.GetLocalProfileAsync(_bed.UserId, _viewerId);

        profile.Should().NotBeNull();
        profile!.TasteProfile!.Affinities.Should().Contain(a => a.DisplayName == "Heist");
        profile.VisibleSections.TasteProfile.Should().BeTrue();
    }
}
