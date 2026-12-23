using System.Security.Claims;
using System.Text.Json;
using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class ExplorePageTests
{
    private ILibraryService _libraries = null!;
    private IDiscoveryService _discovery = null!;
    private IDeviceStorageService _storage = null!;
    private IUserPreferencesService _preferences = null!;
    private ICardPagesHubEvents _hub = null!;
    private const string UserId = "user-1";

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
        var preferences = _preferences = Substitute.For<IUserPreferencesService>();
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        _hub = Substitute.For<ICardPagesHubEvents>();
        ctx.Services.AddSingleton(_hub);
        preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new GeneralPreferencesDto());

        ctx.Services.AddSingleton(_libraries);
        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(social);
        ctx.Services.AddSingleton(preferences);
        _storage = Substitute.For<IDeviceStorageService>();
        _storage.Get(PreferenceKeys.LAST_ACTIVE_USER_ID).Returns(UserId);
        ctx.Services.AddSingleton(_storage);
        ctx.Services.AddSingleton<AuthenticationStateProvider>(new SignedOut());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        return ctx;
    }

    private void Remember(string userId, params string[] titles) =>
        _storage.Get(PreferenceKeys.EXPLORE_CACHE).Returns(JsonSerializer.Serialize(new
        {
            UserId = userId,
            LibraryGroups = titles.Select(title => new { Id = Guid.NewGuid(), Title = title, MediaType = "Movie" }).ToList(),
            ShowSocialDirectory = false,
            CanDiscover = false
        }));

    private sealed class SignedOut : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Test]
    public void Render_ShouldShowWhatTheDeviceRemembers_BeforeTheServerAnswers()
    {
        using var ctx = CreateContext(discover: false);
        Remember(UserId, "Films", "Series");
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<List<LibraryGroupDto>>().Task);

        var cut = ctx.Render<ExplorePage>();

        // The groups come from the device; the other users card from the call that answered.
        CardTitles(cut).Should().Equal("Films", "Series", "OtherUsers");
        cut.FindAll(".k7-spinner").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldIgnoreTheSnapshot_WhenAnotherAccountLeftIt()
    {
        using var ctx = CreateContext(discover: false);
        Remember("someone-else", "Their films");
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<List<LibraryGroupDto>>().Task);

        var cut = ctx.Render<ExplorePage>();

        CardTitles(cut).Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldRememberTheCards_WhenTheServerAnswered()
    {
        using var ctx = CreateContext(discover: true, Group("Films"));

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => _storage.Received().Set(
            PreferenceKeys.EXPLORE_CACHE,
            Arg.Is<string>(json => json.Contains("Films") && json.Contains("\"canDiscover\":true"))));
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
    public void Render_ShouldFollowTheArrangement_AndPutNewCardsLast()
    {
        var films = Group("Films");
        var series = Group("Series");
        using var ctx = CreateContext(discover: true, films, series);
        _preferences.GetCardPageLayoutAsync(CardPage.Explore, Arg.Any<CancellationToken>()).Returns(new CardPageLayoutDto
        {
            Entries =
            [
                new() { Card = CardPageCards.Discover },
                new() { Card = CardPageCards.Users, Hidden = true },
                new() { Card = CardPageCards.Group(series.Id) }
            ]
        });

        var cut = ctx.Render<ExplorePage>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("Discover", "Series", "Films"));
    }

    [Test]
    public void Render_ShouldFollowAnotherDevice_WhenItArrangesThePage()
    {
        using var ctx = CreateContext(discover: true, Group("Films"));
        var cut = ctx.Render<ExplorePage>();
        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("Films", "Discover", "OtherUsers"));
        _preferences.GetCardPageLayoutAsync(CardPage.Explore, Arg.Any<CancellationToken>())
            .Returns(new CardPageLayoutDto { Entries = [new() { Card = CardPageCards.Users }] });

        _hub.CardPagesUpdated += Raise.Event<Action>();

        cut.WaitForAssertion(() => CardTitles(cut).Should().Equal("OtherUsers", "Films", "Discover"));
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
