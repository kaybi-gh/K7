using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>Public links of every member's retrospective, one sheet per link, and the empty states.</summary>
[TestFixture]
public class AdminRetrospectivesPanelTests
{
    private const string Row = "[data-testid='retrospective-link']";
    private const string Sheet = "[data-testid='retrospective-sheet']";
    private const string Revoke = ".retrospective-revoke";

    private IServerPreferencesService _preferences = null!;
    private IRetrospectiveService _retrospectives = null!;
    private IK7Snackbar _snackbar = null!;

    private static readonly ServerFeatureFlagsDto On = new()
    {
        RetrospectivesEnabled = true,
        RetrospectivePublicLinksEnabled = true
    };

    private BunitContext CreateContext(ServerFeatureFlagsDto flags, params RetrospectiveLinkDto[] links)
    {
        var ctx = new BunitContext();

        _preferences = Substitute.For<IServerPreferencesService>();
        _preferences.GetServerFeatureFlagsAsync(Arg.Any<CancellationToken>()).Returns(flags);
        ctx.Services.AddSingleton(_preferences);

        _retrospectives = Substitute.For<IRetrospectiveService>();
        _retrospectives.GetRetrospectiveLinksPageAsync(default!, default, default).ReturnsForAnyArgs(
            new PaginatedListDto<RetrospectiveLinkDto> { Items = links, TotalCount = links.Length });
        ctx.Services.AddSingleton(_retrospectives);
        ctx.Services.AddSingleton(Substitute.For<IPageFilterStorage>());
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminRetrospectivesPanel>(ctx);
        AddLocalizer<AdminRetrospectiveSettingsPanel>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
    }

    private static RetrospectiveLinkDto Link(string owner, RetrospectiveLinkStatus status = RetrospectiveLinkStatus.Active) => new()
    {
        Id = Guid.NewGuid(),
        From = new DateOnly(2025, 1, 1),
        To = new DateOnly(2025, 12, 31),
        Created = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero),
        Status = status,
        AccessCount = 3,
        OwnerDisplayName = owner
    };

    [Test]
    public void Page_ShouldLeadToTheSettings_WhenRetrospectivesAreOff()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto());

        var cut = ctx.Render<AdminRetrospectivesPanel>();

        cut.Find("[data-testid='retrospectives-enable']").GetAttribute("href")
            .Should().Be(AdminRetrospectiveSettingsPanel.BasePath);
        cut.FindAll(Row).Should().BeEmpty();
        _retrospectives.DidNotReceiveWithAnyArgs().GetRetrospectiveLinksPageAsync(default!, default, default);
    }

    [Test]
    public void Header_ShouldOfferTheSettings_WhenRetrospectivesAreOn()
    {
        using var ctx = CreateContext(On, Link("Ada"));

        ctx.Render<AdminRetrospectivesPanel>().Find("[data-testid='retrospectives-settings']")
            .GetAttribute("href").Should().Be(AdminRetrospectiveSettingsPanel.BasePath);
    }

    [Test]
    public void Page_ShouldSayThereIsNoLink_WhenRetrospectivesAreOnWithoutLinks()
    {
        using var ctx = CreateContext(On);

        var cut = ctx.Render<AdminRetrospectivesPanel>();

        cut.FindAll("[data-testid='retrospectives-empty']").Should().ContainSingle();
        cut.FindAll("[data-testid='retrospectives-links-settings']").Should().BeEmpty();
    }

    [Test]
    public void Page_ShouldLeadToTheSettings_WhenThereIsNoLinkBecausePublicLinksAreOff()
    {
        using var ctx = CreateContext(On with { RetrospectivePublicLinksEnabled = false });

        ctx.Render<AdminRetrospectivesPanel>().Find("[data-testid='retrospectives-links-settings']")
            .GetAttribute("href").Should().Be(AdminRetrospectiveSettingsPanel.BasePath);
    }

    [Test]
    public void Page_ShouldShowOneRowPerLinkAndTheSheetOfTheFirst_WhenNoneIsSelected()
    {
        using var ctx = CreateContext(On, Link("Ada"), Link("Grace", RetrospectiveLinkStatus.Revoked));

        var cut = ctx.Render<AdminRetrospectivesPanel>();

        cut.FindAll(Row).Should().HaveCount(2);
        cut.Find($"{Sheet} [data-testid='retrospective-owner']").TextContent.Should().Be("Ada");
        cut.Find($"{Sheet} [data-testid='retrospective-period']").TextContent.Should().Be("2025");
    }

    [Test]
    public void Sheet_ShouldBeTheSelectedLink_WhenItsKeyIsInTheAddress()
    {
        var grace = Link("Grace", RetrospectiveLinkStatus.Revoked);
        using var ctx = CreateContext(On, Link("Ada"), grace);

        var cut = ctx.Render<AdminRetrospectivesPanel>(p => p.Add(c => c.ItemKey, grace.Id.ToString("N")));

        cut.Find($"{Sheet} [data-testid='retrospective-owner']").TextContent.Should().Be("Grace");
        cut.FindAll(Revoke).Should().BeEmpty();
    }

    [Test]
    public void Search_ShouldKeepOnlyTheLinksOfTheMatchingMember()
    {
        using var ctx = CreateContext(On, Link("Ada"), Link("Grace"));
        var cut = ctx.Render<AdminRetrospectivesPanel>();

        cut.Find("[data-testid='retrospectives-search']").Input("gra");

        cut.WaitForAssertion(() => cut.FindAll(Row).Should().ContainSingle(), TimeSpan.FromSeconds(5));
    }

    [Test]
    public void Load_ShouldKeepTheLinksOfOneMember_WhenTheAddressNamesThemAndTheServerIsOld()
    {
        var graceId = Guid.NewGuid();
        using var ctx = CreateContext(On, Link("Ada"), Link("Grace"));
        ctx.Services.GetRequiredService<IUserAdminService>().GetUsersAsync(Arg.Any<CancellationToken>())
            .Returns([new UserDto
            {
                Id = graceId,
                UserName = "Grace",
                Role = "User",
                Created = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero),
                IsActive = true,
                IsGuest = false,
                HasPin = false,
                CapabilityOverrides = [],
                LibraryExclusions = [],
                MediaExclusions = []
            }]);
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo(AdminRetrospectivesPanel.UserHref(graceId));

        ctx.Render<AdminRetrospectivesPanel>().FindAll(Row).Should().ContainSingle()
            .Which.TextContent.Should().Contain("Grace");
    }

    [Test]
    public void Revoke_ShouldRevokeTheLinkAndLoadTheListAgain()
    {
        var ada = Link("Ada");
        using var ctx = CreateContext(On, ada);
        var cut = ctx.Render<AdminRetrospectivesPanel>();

        cut.Find(Revoke).Click();

        _retrospectives.Received(1).RevokeRetrospectiveLinkAsync(ada.Id, Arg.Any<CancellationToken>());
        _retrospectives.ReceivedWithAnyArgs(2).GetRetrospectiveLinksPageAsync(default!, default, default);
        _snackbar.Received(1).Add("Revoked", K7Severity.Success);
    }

    [Test]
    public void Page_ShouldOfferToTryAgain_WhenTheLinksCannotBeLoaded()
    {
        using var ctx = CreateContext(On);
        _retrospectives.GetRetrospectiveLinksPageAsync(default!, default, default)
            .ReturnsForAnyArgs<PaginatedListDto<RetrospectiveLinkDto>>(_ => throw new HttpRequestException());

        ctx.Render<AdminRetrospectivesPanel>().FindAll("[data-testid='retrospectives-load-failed']")
            .Should().ContainSingle();
    }

    [Test]
    public void Settings_ShouldSaveTheSwitchOnTheFlagsAsTheServerHasThem()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto());
        var cut = ctx.Render<AdminRetrospectiveSettingsPanel>();

        cut.Find("[aria-label='Enabled'] input").Change(true);

        _preferences.Received(1).UpdateServerFeatureFlagsAsync(
            Arg.Is<ServerFeatureFlagsDto>(saved => saved.RetrospectivesEnabled && !saved.RetrospectivePublicLinksEnabled),
            Arg.Any<CancellationToken>());
    }
}
