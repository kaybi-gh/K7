using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class ExplorePageTests
{
    private ILibraryService _libraries = null!;
    private IDiscoveryService _discovery = null!;

    private BunitContext CreateContext(bool discover, params LibraryGroupDto[] groups)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        _libraries = Substitute.For<ILibraryService>();
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>()).Returns([.. groups]);
        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { DiscoverEnabled = discover });
        var social = Substitute.For<ISocialUserService>();
        social.GetSocialDiscoveryStateAsync(Arg.Any<CancellationToken>()).Returns(new SocialDiscoveryStateDto { ShowDirectory = true });
        var preferences = Substitute.For<IUserPreferencesService>();
        preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new GeneralPreferencesDto());

        ctx.Services.AddSingleton(_libraries);
        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(social);
        ctx.Services.AddSingleton(preferences);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        return ctx;
    }

    private static LibraryGroupDto Group(string title) =>
        new() { Id = Guid.NewGuid(), Title = title, MediaType = LibraryMediaType.Movie };

    private static List<string> CardTitles(IRenderedComponent<ExplorePage> cut) =>
        [.. cut.FindAll(".k7-category-card__title").Select(title => title.TextContent.Trim())];

    [Test]
    public void Render_ShouldPutDiscoverAfterTheLibraryGroups_WhenTheAccountMayDiscover()
    {
        using var ctx = CreateContext(discover: true, Group("Films"), Group("Series"));

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("Films", "Series", "Discover", "OtherUsers"));
    }

    [Test]
    public void Render_ShouldHideDiscover_WhenTheAccountMayNotDiscover()
    {
        using var ctx = CreateContext(discover: false, Group("Films"));

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("Films", "OtherUsers"));
        cut.FindAll("[data-testid='explore-discover']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldHideDiscover_WhenTheServerCannotSayWhatIsOn()
    {
        using var ctx = CreateContext(discover: true, Group("Films"));
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("Films", "OtherUsers"));
    }

    [Test]
    public void Render_ShouldStillOfferDiscover_WhenNoLibraryGroupIsShown()
    {
        using var ctx = CreateContext(discover: true);

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Contain("Discover"));
        cut.Markup.Should().NotContain("EmptyStateTitle");
    }

    [Test]
    public void Click_ShouldOpenDiscover_WhenTheDiscoverCardIsPressed()
    {
        using var ctx = CreateContext(discover: true, Group("Films"));
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = ctx.Render<ExplorePage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='explore-discover']").Should().NotBeNull());

        cut.Find("[data-testid='explore-discover']").Click();

        new Uri(navigation.Uri).AbsolutePath.Should().Be("/discover");
    }
}
