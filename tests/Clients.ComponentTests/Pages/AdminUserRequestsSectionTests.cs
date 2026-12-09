using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminUserRequestsSectionTests
{
    private static readonly Guid UserId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private IDiscoveryService _discovery = null!;
    private IK7Snackbar _snackbar = null!;

    private BunitContext CreateContext(AdminUserMediaRequestsDto data)
    {
        var ctx = new BunitContext();

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(data);
        ctx.Services.AddSingleton(_discovery);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        AddLocalizer<AdminUserRequestsSection>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    /// <summary>Each key is its own text, followed by its first argument so a formatted value stays visible.</summary>
    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        ctx.Services.AddSingleton(localizer);
    }

    private static AdminUserMediaRequestsDto Data(bool requestsEnabled = true, UserMediaRequestPolicyDto? policy = null) => new()
    {
        RequestsEnabled = requestsEnabled,
        RequestCount = 4,
        Policy = policy ?? new UserMediaRequestPolicyDto(),
        ServerQuotas = new Dictionary<string, MediaRequestQuotaDto>
        {
            [MediaRequestQuotaKinds.Movie] = new() { Limit = 5, Days = 7 },
            [MediaRequestQuotaKinds.Serie] = new() { Limit = 0, Days = 7 },
            [MediaRequestQuotaKinds.Album] = new() { Limit = 10, Days = 30 },
            [MediaRequestQuotaKinds.Artist] = new() { Limit = 1, Days = 7 }
        },
        DefaultRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum] }
    };

    private static IRenderedComponent<AdminUserRequestsSection> Render(BunitContext ctx, bool isAdministrator = false) =>
        ctx.Render<AdminUserRequestsSection>(p => p
            .Add(c => c.UserId, UserId)
            .Add(c => c.IsAdministrator, isAdministrator));

    private static void Pick(IRenderedComponent<AdminUserRequestsSection> cut, string testId, string option) =>
        cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    [Test]
    public void Render_ShouldShowNothing_WhenRequestsAreOffOnTheServer()
    {
        using var ctx = CreateContext(Data(requestsEnabled: false));

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheServerFails()
    {
        using var ctx = CreateContext(Data());
        _discovery.GetUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<AdminUserMediaRequestsDto>(new HttpRequestException("down")));

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().BeEmpty();
    }

    [Test]
    public void Shortcut_ShouldCountTheRequests_AndOpenTheQueueFilteredOnTheAccount()
    {
        using var ctx = CreateContext(Data());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        var cut = Render(ctx);
        var shortcut = cut.Find(".user-requests__queue");
        shortcut.QuerySelector(".k7-chip")!.TextContent.Should().Contain("4");
        shortcut.Click();

        navigation.Uri.Should().EndWith($"/admin/requests?requester={UserId:N}");
    }

    [Test]
    public void Render_ShouldOfferTheQuotasAndTheRights_FollowingTheServerByDefault()
    {
        using var ctx = CreateContext(Data());

        var cut = Render(ctx);

        cut.Find("[data-testid='user-quota-movie-mode'] .k7-select-text").TextContent.Should().Contain("QuotaServer");
        cut.Markup.Should().Contain("ServerQuota 5").And.Contain("ServerQuotaUnlimited");
        cut.Find("[data-testid='user-rights-music-mode'] .k7-select-text").TextContent.Should().Contain("RightsServer RightMusicAlbum");
        cut.FindAll("[data-testid='user-rights-music']").Should().BeEmpty("the rights of the server apply");
    }

    [Test]
    public void Quota_ShouldSaveACustomOneStartingFromTheServer_ThenItsNewLimit()
    {
        using var ctx = CreateContext(Data());
        var cut = Render(ctx);

        Pick(cut, "user-quota-album-mode", "QuotaCustom {0}");

        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy =>
                policy.Quotas[MediaRequestQuotaKinds.Album] == new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Custom, Limit = 10, Days = 30 }),
            Arg.Any<CancellationToken>());

        cut.Find("[aria-label='QuotaAlbum {0} QuotaLimit {0}']").Change("3");

        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy =>
                policy.Quotas[MediaRequestQuotaKinds.Album] == new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Custom, Limit = 3, Days = 30 }),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Quota_ShouldSaveUnlimited_WhenItIsPicked()
    {
        using var ctx = CreateContext(Data());
        var cut = Render(ctx);

        Pick(cut, "user-quota-movie-mode", "QuotaUnlimited {0}");

        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy => policy.Quotas[MediaRequestQuotaKinds.Movie].Mode == MediaRequestQuotaMode.Unlimited),
            Arg.Any<CancellationToken>());
        cut.FindAll("[aria-label='QuotaMovie {0} QuotaLimit {0}']").Should().BeEmpty("an unlimited quota has no field");
    }

    [Test]
    public void Rights_ShouldStartFromTheServer_ThenSaveWhatIsTicked()
    {
        using var ctx = CreateContext(Data());
        var cut = Render(ctx);

        Pick(cut, "user-rights-music-mode", "RightsCustom {0}");
        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy => policy.MusicRights!.SequenceEqual(new[] { MediaRequestRights.MusicAlbum })),
            Arg.Any<CancellationToken>());

        Pick(cut, "user-rights-music", "RightMusicFollow {0}");
        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy => policy.MusicRights!.SequenceEqual(
                new[] { MediaRequestRights.MusicAlbum, MediaRequestRights.MusicFollow })),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void SerieRights_ShouldStartFromTheServer_ThenSaveWhatIsTicked()
    {
        using var ctx = CreateContext(Data());
        var cut = Render(ctx);
        cut.FindAll("[data-testid='user-rights-series']").Should().BeEmpty("the rights of the server apply");

        Pick(cut, "user-rights-series-mode", "RightsCustom {0}");
        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy => policy.SerieRights!.SequenceEqual(MediaRequestRights.Series) && policy.MusicRights == null),
            Arg.Any<CancellationToken>());

        Pick(cut, "user-rights-series", "RightSerieWatching {0}");
        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId,
            Arg.Is<UserMediaRequestPolicyDto>(policy => policy.SerieRights!.SequenceEqual(
                new[] { MediaRequestRights.SerieWhole, MediaRequestRights.SerieSeason, MediaRequestRights.SerieUpcoming })),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rights_ShouldFollowTheServerAgain_WhenItsDefaultIsPicked()
    {
        using var ctx = CreateContext(Data(policy: new UserMediaRequestPolicyDto { MusicRights = [] }));
        var cut = Render(ctx);

        cut.Find("[data-testid='user-rights-music'] .k7-select-text").TextContent.Should().Contain("RightsNone");
        Pick(cut, "user-rights-music-mode", "RightsServer RightMusicAlbum {0}");

        _discovery.Received(1).UpdateUserMediaRequestPolicyAsync(
            UserId, Arg.Is<UserMediaRequestPolicyDto>(policy => policy.MusicRights == null), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldPutTheFormerValueBack_WhenTheServerRefuses()
    {
        using var ctx = CreateContext(Data());
        _discovery.UpdateUserMediaRequestPolicyAsync(Arg.Any<Guid>(), Arg.Any<UserMediaRequestPolicyDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("refused")));
        var cut = Render(ctx);

        Pick(cut, "user-quota-movie-mode", "QuotaUnlimited {0}");

        cut.Find("[data-testid='user-quota-movie-mode'] .k7-select-text").TextContent.Should().Contain("QuotaServer");
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("refused")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public void Render_ShouldOnlyLinkToTheQueue_ForAnAdministrator()
    {
        using var ctx = CreateContext(Data());

        var cut = Render(ctx, isAdministrator: true);

        cut.FindAll(".user-requests__queue").Should().ContainSingle();
        cut.Find("[data-testid='user-requests-admin']").TextContent.Should().Contain("AdministratorHint");
        cut.FindAll("[data-testid='user-quota-movie']").Should().BeEmpty();
        cut.FindAll("[data-testid='user-rights-music-mode']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowOnlyTheShortcut_WhenOnlyProblemReportsAreOn()
    {
        using var ctx = CreateContext(Data(requestsEnabled: false) with { IssuesEnabled = true, IssueCount = 2 });

        var cut = Render(ctx);

        cut.FindAll("[data-testid='user-requests']").Should().HaveCount(1);
        cut.FindAll(".user-requests__queue").Should().HaveCount(1);
        cut.FindAll("[data-testid='user-quota-movie-mode']").Should().BeEmpty("quotas only count requests");
        cut.FindAll("[data-testid='user-rights-music-mode']").Should().BeEmpty("rights only apply to requests");
    }

    [Test]
    public void Shortcut_ShouldCountTheProblemsWithTheRequests()
    {
        using var ctx = CreateContext(Data() with { IssuesEnabled = true, IssueCount = 2 });

        var cut = Render(ctx);

        cut.Find(".user-requests__queue .k7-chip").TextContent.Should().Contain("6");
    }
}
