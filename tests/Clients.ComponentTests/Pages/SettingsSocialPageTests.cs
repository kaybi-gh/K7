using AngleSharp.Dom;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class SettingsSocialPageTests
{
    private const int Share = 0;
    private const int View = 1;

    [Test]
    public void Profile_ShouldCoverEveryKindOfContent_OnItsOwnSideOnly()
    {
        var privacy = new FederationPrivacySettingsDto();
        using var ctx = Context(privacy);
        var cut = ctx.Render<SettingsSocialPage>();
        Active(cut, Share).Should().Be(0);

        Options(cut, Share)[1].Click();

        Scopes(privacy.Share).Should().OnlyContain(scope => scope == VisibilityScope.LocalServer);
        Scopes(privacy.View).Should().OnlyContain(scope => scope == VisibilityScope.Nobody);
        Active(cut, Share).Should().Be(1);
        Active(cut, View).Should().Be(0);
    }

    [TestCase(false, "FederationOffNote")]
    [TestCase(true, "FederationDirectPeersNote")]
    public void LinkedServers_ShouldBeOneChoice_WithOrWithoutFederation(bool federation, string note)
    {
        var privacy = new FederationPrivacySettingsDto();
        using var ctx = Context(privacy, federation);
        var cut = ctx.Render<SettingsSocialPage>();
        var texts = ctx.Services.GetRequiredService<IStringLocalizer<SettingsSocialPage>>();

        Options(cut, Share)[2].Click();
        Options(cut, View)[2].Click();

        Scopes(privacy.Share).Should().OnlyContain(scope => scope == VisibilityScope.Federation);
        Scopes(privacy.View).Should().OnlyContain(scope => scope == VisibilityScope.Federation);
        cut.Find(".social-matrix__note").TextContent.Should().Be(texts[note].Value);
    }

    [Test]
    public void Custom_ShouldBringTheLinesBack_AfterTryingAProfile()
    {
        var privacy = new FederationPrivacySettingsDto
        {
            Share = new FederationContentVisibilityDto { Reviews = VisibilityScope.LocalServer }
        };
        using var ctx = Context(privacy);
        var cut = ctx.Render<SettingsSocialPage>();
        Active(cut, Share).Should().Be(3);
        cut.Find("details").HasAttribute("open").Should().BeTrue();

        Options(cut, Share)[0].Click();
        privacy.Share.Reviews.Should().Be(VisibilityScope.Nobody);

        Options(cut, Share)[3].Click();

        privacy.Share.Reviews.Should().Be(VisibilityScope.LocalServer);
        privacy.Share.PlaybackHistory.Should().Be(VisibilityScope.Nobody);
        Active(cut, Share).Should().Be(3);
    }

    [Test]
    public void Profile_ShouldReadCustom_WhenEveryLineNamesPeople()
    {
        var people = VisibilityScope.SpecificPeople;
        using var ctx = Context(new FederationPrivacySettingsDto
        {
            View = new FederationContentVisibilityDto
            {
                Reviews = people,
                Collections = people,
                Playlists = people,
                DynamicPlaylists = people,
                PlaybackHistory = people,
                TasteProfile = people,
                Retrospective = people
            }
        });

        var cut = ctx.Render<SettingsSocialPage>();

        Active(cut, View).Should().Be(3);
    }

    private static VisibilityScope[] Scopes(FederationContentVisibilityDto side) =>
    [
        side.Reviews, side.Collections, side.Playlists, side.DynamicPlaylists,
        side.PlaybackHistory, side.TasteProfile, side.Retrospective
    ];

    private static IReadOnlyList<IElement> Options(IRenderedComponent<SettingsSocialPage> cut, int side) =>
        [.. cut.FindAll(".social-profiles .k7-option-list")[side].QuerySelectorAll("button")];

    private static int Active(IRenderedComponent<SettingsSocialPage> cut, int side) =>
        Options(cut, side).ToList().FindIndex(option => option.GetAttribute("aria-checked") == "true");

    private static BunitContext Context(FederationPrivacySettingsDto privacy, bool federation = false)
    {
        var reviews = Substitute.For<IReviewService>();
        reviews.GetFederationPrivacyAsync(Arg.Any<CancellationToken>()).Returns(privacy);
        reviews.GetReviewPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new ReviewPreferencesDto());
        var preferences = Substitute.For<IServerPreferencesService>();
        preferences.GetServerFeatureFlagsAsync(Arg.Any<CancellationToken>())
            .Returns(new ServerFeatureFlagsDto { FederationEnabled = federation });

        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(reviews);
        ctx.Services.AddSingleton(preferences);
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        return ctx;
    }
}
