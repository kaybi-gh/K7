using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Federation.Queries.GetFederationSocialTasteProfile;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Domain.Entities.Federation;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Theming;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class TasteProfileSharingTests
{
    private RecommendationTestBed _bed = null!;
    private PeerServer _peer = null!;
    private IPeerAuthorizationService _peerAuthorization = null!;
    private IUserFederationPrivacyService _privacyService = null!;
    private IContentVisibilityEvaluator _visibility = null!;
    private FederationPrivacySettingsDto _ownerPrivacy = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new RecommendationTestBed();
        _peer = new PeerServer { Id = Guid.NewGuid(), Name = "peer", BaseUrl = "https://peer.test" };
        var viewer = new FederatedUserRef { OriginUserId = Guid.NewGuid(), DisplayName = "remote" };

        _peerAuthorization = Substitute.For<IPeerAuthorizationService>();
        _peerAuthorization.ResolvePeerWithViewerAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((_peer, viewer));

        _ownerPrivacy = new FederationPrivacySettingsDto();
        _privacyService = Substitute.For<IUserFederationPrivacyService>();
        _privacyService.GetPrivacyAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns(_ => _ownerPrivacy);

        _visibility = Substitute.For<IContentVisibilityEvaluator>();
        _visibility.IsFederationSocialEnabledAsync(FederationContentType.TasteProfile, true, _peer.Id, Arg.Any<CancellationToken>())
            .Returns(true);

        // The evaluator is the real rule for scopes: here it only says yes to a shared scope.
        _visibility.CanViewFederatedAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), FederationContentType.TasteProfile,
                Arg.Any<VisibilityScope>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<VisibilityScope>() == VisibilityScope.Federation);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void FederationPrivacySettings_ShouldNotShareNorShowTasteProfiles_ByDefault()
    {
        var privacy = new FederationPrivacySettingsDto();

        privacy.Share.TasteProfile.Should().Be(VisibilityScope.Nobody);
        privacy.View.TasteProfile.Should().Be(VisibilityScope.Nobody);
    }

    [Test]
    public void ToDto_ShouldKeepLikedAffinitiesOnly_AndDropIdsForAnotherServer()
    {
        var liked = Guid.NewGuid();
        var profile = new TasteProfile(
            [
                new TasteAffinity(TasteAffinityKind.Genre, liked, liked.ToString(), "Heist", 4, 3),
                new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "b", "Western", 2, 2),
                new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "c", "Horror", -3, 2),
                new TasteAffinity(TasteAffinityKind.Decade, null, "1990", "1990s", 1, 1),
                new TasteAffinity(TasteAffinityKind.Actor, Guid.NewGuid(), "e", "Lead actor", 2, 3),
                new TasteAffinity(TasteAffinityKind.Person, Guid.NewGuid(), "f", "Merged person", 5, 3),
                new TasteAffinity(TasteAffinityKind.Director, Guid.NewGuid(), "g", "Director", 3, 2),
                new TasteAffinity(TasteAffinityKind.Artist, Guid.NewGuid(), "h", "Band", 2, 2, TasteDomain.Music),
                new TasteAffinity(TasteAffinityKind.Genre, liked, liked.ToString(), "Heist", 1, 1, TasteDomain.Music),
                new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "i", "Jazz", 6, 4, TasteDomain.Music)
            ],
            new HashSet<Guid>(),
            5,
            DateTimeOffset.UtcNow)
        {
            VideoSampleSize = 3,
            MusicSampleSize = 2,
            MusicPlayCount = 40
        };

        var local = profile.ToDto(maxPerKind: 1);
        var remote = profile.ToDto(maxPerKind: 1, includeEntityIds: false);

        // Video first, then music, each with its own strongest genre.
        local.Affinities.Select(a => a.DisplayName).Should().Equal("Heist", "Director", "Lead actor", "1990s", "Jazz", "Band");
        local.Affinities.Select(a => a.Domain).Should().Equal(
            TasteDomain.Video, TasteDomain.Video, TasteDomain.Video, TasteDomain.Video, TasteDomain.Music, TasteDomain.Music);
        local.VideoSampleSize.Should().Be(3);
        local.MusicSampleSize.Should().Be(2);
        local.MusicPlayCount.Should().Be(40);
        local.Affinities[0].EntityId.Should().Be(liked);
        local.Affinities[0].Score.Should().Be(1);
        remote.Affinities.Should().OnlyContain(a => a.EntityId == null);
        remote.SampleSize.Should().Be(5);
    }

    [Test]
    public async Task FederationHandle_ShouldReturnNothing_WhenOwnerDoesNotShareTheirTasteProfile()
    {
        await AddTasteAsync();

        var result = await CreateHandler().Handle(Query(), CancellationToken.None);

        result.Affinities.Should().BeEmpty();
    }

    [Test]
    public async Task FederationHandle_ShouldReturnNothing_WhenServerPolicyDoesNotSendTasteProfilesOut()
    {
        await AddTasteAsync();
        _ownerPrivacy.Share.TasteProfile = VisibilityScope.Federation;
        _visibility.IsFederationSocialEnabledAsync(FederationContentType.TasteProfile, true, _peer.Id, Arg.Any<CancellationToken>())
            .Returns(false);

        var result = await CreateHandler().Handle(Query(), CancellationToken.None);

        result.Affinities.Should().BeEmpty();
    }

    [Test]
    public async Task FederationHandle_ShouldReturnTasteWithoutLocalIds_WhenOwnerAndServerShareIt()
    {
        await AddTasteAsync();
        _ownerPrivacy.Share.TasteProfile = VisibilityScope.Federation;

        var result = await CreateHandler().Handle(Query(), CancellationToken.None);

        result.Affinities.Should().Contain(a => a.Kind == TasteAffinityKind.Genre && a.DisplayName == "Heist");
        result.Affinities.Should().OnlyContain(a => a.EntityId == null);
    }

    [Test]
    public void MediaPageRows_ShouldBeShownByDefault_AndCountAsAChoiceOnceHidden()
    {
        var settings = new AppearanceSettingsDto();
        settings.PageSkin().HideSimilar.Should().BeFalse();
        settings.PageSkin().HideSamePerson.Should().BeFalse();
        settings.OwnsMediaPages.Should().BeFalse();

        var skin = settings.SharedPageSkin();
        skin.HideSimilar = true;
        settings.SetSharedPageSkin(skin);

        settings.OwnsMediaPages.Should().BeTrue();
        settings.PageSkin(K7.Shared.Enums.MediaPageKind.Movie).HideSimilar.Should().BeTrue();

        var copy = new AppearanceSettingsDto();
        copy.CopyMediaPagesFrom(settings);
        copy.MediaPageHideSimilar.Should().BeTrue();

        settings.ResetMediaPages();
        settings.MediaPageHideSimilar.Should().BeFalse();
    }

    private async Task AddTasteAsync()
    {
        foreach (var name in (string[])["One", "Two", "Three"])
            _bed.AddCompletedState(_bed.AddMovie(name, ["Heist"]));
        await _bed.SaveAsync();
    }

    private GetFederationSocialTasteProfileQuery Query() => new("client", "assertion", _bed.UserId);

    private GetFederationSocialTasteProfileQueryHandler CreateHandler() =>
        new(_peerAuthorization, _bed.Context, _privacyService, _visibility, _bed.TasteProfileService);
}
