using System.Security.Claims;
using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Shares;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Clients.ComponentTests.Discovery;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class MySpacePageTests
{
    private const string UserId = "user-1";

    private IDeviceStorageService _storage = null!;
    private IRetrospectiveService _retrospectives = null!;
    private IFeatureAccessService _features = null!;
    private IDiscoveryService _discovery = null!;
    private IMediaSharingAccess _sharing = null!;
    private IUserPreferencesService _preferences = null!;
    private ICardPagesHubEvents _hub = null!;

    private string? _signedInUserId;

    [SetUp]
    public void NobodySignedIn() => _signedInUserId = null;

    private sealed class SignedIn(string? userId) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(userId is null
                ? new ClaimsIdentity()
                : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"))));
    }

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        _storage = Substitute.For<IDeviceStorageService>();
        _storage.Get(PreferenceKeys.LAST_ACTIVE_USER_ID).Returns(UserId);
        _retrospectives = Substitute.For<IRetrospectiveService>();
        _features = Substitute.For<IFeatureAccessService>();
        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto());

        var localizer = Substitute.For<IStringLocalizer<MySpacePage>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));

        _preferences = Substitute.For<IUserPreferencesService>();
        ctx.Services.AddSingleton(_preferences);
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.Services.AddSingleton(localizer);
        ctx.Services.AddSingleton(_storage);
        ctx.Services.AddSingleton<AuthenticationStateProvider>(_ => new SignedIn(_signedInUserId));
        ctx.Services.AddSingleton(_retrospectives);
        ctx.Services.AddSingleton(_features);
        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(Substitute.For<IPlaylistService>());
        ctx.Services.AddSingleton(Substitute.For<ICollectionService>());
        ctx.Services.AddSingleton(Substitute.For<ILibraryService>());
        _sharing = Substitute.For<IMediaSharingAccess>();
        ctx.Services.AddSingleton(_sharing);
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        _hub = Substitute.For<ICardPagesHubEvents>();
        ctx.Services.AddSingleton(_hub);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());

        return ctx;
    }

    private void Remember(string userId) =>
        _storage.Get(PreferenceKeys.MY_SPACE_CACHE).Returns(JsonSerializer.Serialize(new
        {
            UserId = userId,
            PlaylistCount = 0,
            CollectionCount = 0,
            CanRate = true,
            HasMusicLibrary = false,
            CanShare = false,
            HasRetrospective = true
        }));

    [Test]
    public void Render_ShouldShowWhatTheDeviceRemembers_BeforeTheServerAnswers()
    {
        using var ctx = CreateContext();
        Remember(UserId);
        var pending = new TaskCompletionSource<bool>();
        _features.HasCapabilityAsync(Capability.CanRate).Returns(pending.Task);

        var cut = ctx.Render<MySpacePage>();

        cut.Markup.Should().Contain("RetrospectiveDesc").And.Contain("ReviewsDesc");
        cut.Markup.Should().NotContain("HitParadeDesc").And.NotContain("SharesDesc");
    }

    [Test]
    public void Render_ShouldIgnoreWhatAnotherAccountWasShown()
    {
        using var ctx = CreateContext();
        Remember("someone-else");
        var pending = new TaskCompletionSource<bool>();
        _features.HasCapabilityAsync(Capability.CanRate).Returns(pending.Task);

        var cut = ctx.Render<MySpacePage>();

        cut.Markup.Should().NotContain("RetrospectiveDesc").And.NotContain("ReviewsDesc");
    }

    [Test]
    public void Render_ShouldCorrectTheRememberedEntries_AndKeepTheAnswerOfTheServer()
    {
        using var ctx = CreateContext();
        Remember(UserId);
        _features.HasCapabilityAsync(Capability.CanRate).Returns(false);
        _retrospectives.GetRetrospectiveAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new RetrospectiveAvailabilityDto { Enabled = true });

        var cut = ctx.Render<MySpacePage>();

        cut.WaitForAssertion(() => cut.Markup.Should().NotContain("ReviewsDesc"));
        cut.Markup.Should().Contain("RetrospectiveDesc");
        _storage.Received().Set(
            PreferenceKeys.MY_SPACE_CACHE,
            Arg.Is<string>(json => json.Contains("\"UserId\":\"user-1\"")
                && json.Contains("\"CanRate\":false")
                && json.Contains("\"HasRetrospective\":true")));
    }

    [Test]
    public void Render_ShouldRememberWhatAnswered_WhenOneCallNeverAnswers()
    {
        using var ctx = CreateContext();
        _features.HasCapabilityAsync(Capability.CanRate).Returns(true);
        _retrospectives.GetRetrospectiveAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<RetrospectiveAvailabilityDto>().Task);

        ctx.Render<MySpacePage>();

        _storage.Received().Set(
            PreferenceKeys.MY_SPACE_CACHE,
            Arg.Is<string>(json => json.Contains("\"CanRate\":true")));
    }

    [Test]
    public void Render_ShouldKeepARememberedEntry_WhenTheServerCannotBeReached()
    {
        using var ctx = CreateContext();
        Remember(UserId);
        _features.HasCapabilityAsync(Capability.CanRate).Returns(true);
        _retrospectives.GetRetrospectiveAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<RetrospectiveAvailabilityDto>(_ => throw new HttpRequestException());

        var cut = ctx.Render<MySpacePage>();

        cut.WaitForAssertion(() => _storage.Received().Set(PreferenceKeys.MY_SPACE_CACHE, Arg.Any<string>()));
        cut.Markup.Should().Contain("RetrospectiveDesc");
    }

    [Test]
    public void Render_ShouldRememberForTheSignedInAccount_WhenTheDeviceNeverKeptAnAccount()
    {
        // A browser signed in with a password: no last account on the device.
        _signedInUserId = UserId;
        using var ctx = CreateContext();
        _storage.Get(PreferenceKeys.LAST_ACTIVE_USER_ID).Returns((string?)null);
        _storage.Get(PreferenceKeys.MY_SPACE_CACHE).Returns(JsonSerializer.Serialize(new { UserId, HasRetrospective = true }));
        _retrospectives.GetRetrospectiveAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<RetrospectiveAvailabilityDto>(_ => throw new HttpRequestException());

        var cut = ctx.Render<MySpacePage>();

        cut.Markup.Should().Contain("RetrospectiveDesc", "what the last visit found shows at once");
        cut.WaitForAssertion(() => _storage.Received().Set(
            PreferenceKeys.MY_SPACE_CACHE, Arg.Is<string>(json => json.Contains(UserId))));
    }

    [Test]
    public void Render_ShouldKeepTheRememberedShares_WhenTheAnswerStandsInForAFailedCall()
    {
        using var ctx = CreateContext();
        _storage.Get(PreferenceKeys.MY_SPACE_CACHE).Returns(JsonSerializer.Serialize(new { UserId, CanShare = true }));
        _sharing.GetAsync(Arg.Any<CancellationToken>()).Returns(new MediaSharingAvailabilityDto());
        _sharing.LastFetchFailed.Returns(true);

        var cut = ctx.Render<MySpacePage>();

        cut.WaitForAssertion(() => _storage.Received().Set(
            PreferenceKeys.MY_SPACE_CACHE, Arg.Is<string>(json => json.Contains("\"CanShare\":true"))));
        cut.Markup.Should().Contain("SharesDesc");
    }

    [Test]
    public void Render_ShouldFollowTheArrangement()
    {
        _signedInUserId = UserId;
        using var ctx = CreateContext();
        _preferences.GetCardPageLayoutAsync(CardPage.MySpace, Arg.Any<CancellationToken>()).Returns(new CardPageLayoutDto
        {
            Entries = [new() { Card = CardPageCards.History }, new() { Card = CardPageCards.Playlists, Hidden = true }]
        });

        var cut = ctx.Render<MySpacePage>();

        cut.WaitForAssertion(() => cut.FindAll(".k7-category-card__title").Select(title => title.TextContent.Trim())
            .Should().StartWith(["History", "Collections", "Stats"]).And.NotContain("Playlists"));
    }

    [Test]
    public void Render_ShouldFollowAnotherDevice_WhenItArrangesThePage()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpacePage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("HistoryDesc"));
        _preferences.GetCardPageLayoutAsync(CardPage.MySpace, Arg.Any<CancellationToken>())
            .Returns(new CardPageLayoutDto { Entries = [new() { Card = CardPageCards.History, Hidden = true }] });

        _hub.CardPagesUpdated += Raise.Event<Action>();

        cut.WaitForAssertion(() => cut.Markup.Should().NotContain("HistoryDesc"));
    }

    [Test]
    public void Render_ShouldNotListDiscoverNorRequests_WhenTheAccountMayUseThem()
    {
        // Discover is a card of Explore; "My requests" is in the menu of the avatar.
        using var ctx = CreateContext();
        _storage.Get(PreferenceKeys.MY_SPACE_CACHE).Returns(JsonSerializer.Serialize(new { UserId, HasDiscover = true, HasRequests = true }));
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { DiscoverEnabled = true, RequestsEnabled = true, IssuesEnabled = true });

        var cut = ctx.Render<MySpacePage>();

        cut.WaitForAssertion(() => _storage.Received().Set(PreferenceKeys.MY_SPACE_CACHE, Arg.Any<string>()));
        cut.Markup.Should().NotContain("Discover");
        cut.Markup.Should().NotContain("Requests");
        cut.FindAll("[href*='requests']").Should().BeEmpty();
    }
}
