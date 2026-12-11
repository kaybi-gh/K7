using K7.Clients.Shared.UI.Components.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class SerieMissingSeasonsMenuItemTests
{
    private static SerieRequestOptionsDto Options(
        ExternalSeasonState state = ExternalSeasonState.Absent, int? quotaRemaining = null, params string[] rights) =>
        new()
        {
            ExternalId = "95396",
            Title = "Severance",
            Seasons =
            [
                new ExternalSeasonDto { Number = 1, State = ExternalSeasonState.Present },
                new ExternalSeasonDto { Number = 2, State = state }
            ],
            RequestRights = rights.Length > 0 ? rights : [MediaRequestRights.SerieSeason],
            QuotaRemaining = quotaRemaining,
            CanRequest = true
        };

    [Test]
    public void Render_ShouldOfferTheMissingSeasons_AndRaiseTheClick()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var clicks = 0;

        var cut = ctx.Render<SerieMissingSeasonsMenuItem>(parameters => parameters
            .Add(item => item.Options, Options())
            .Add(item => item.OnClick, () => clicks++));

        var entry = cut.Find(".serie-missing-seasons-item");
        entry.TextContent.Trim().Should().Be("RequestMissingSeasons");
        entry.QuerySelector(".ph-paper-plane-tilt").Should().NotBeNull("the request entries of the menus share this icon");
        entry.HasAttribute("disabled").Should().BeFalse();
        entry.Click();
        clicks.Should().Be(1);
    }

    [Test]
    public void Render_ShouldDisableTheEntry_WhileARequestIsOnItsWay()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<SerieMissingSeasonsMenuItem>(parameters => parameters
            .Add(item => item.Options, Options())
            .Add(item => item.Busy, true));

        cut.Find(".serie-missing-seasons-item").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheAccountMayNotAskForSeasons()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<SerieMissingSeasonsMenuItem>(parameters => parameters.Add(item => item.Options, null));

        cut.FindAll(".serie-missing-seasons-item").Should().BeEmpty();
    }

    [Test]
    public void CanAsk_ShouldFollowTheRightsTheSeasonsAndTheQuota()
    {
        SerieMissingSeasonsMenuItem.CanAsk(Options()).Should().BeTrue();
        SerieMissingSeasonsMenuItem.CanAsk(Options(rights: MediaRequestRights.SerieWhole)).Should().BeTrue();
        SerieMissingSeasonsMenuItem.CanAsk(Options(quotaRemaining: 2)).Should().BeTrue();

        SerieMissingSeasonsMenuItem.CanAsk(null).Should().BeFalse("requests or Discover are off for the account");
        SerieMissingSeasonsMenuItem.CanAsk(Options(ExternalSeasonState.Requested)).Should().BeFalse("no season is missing");
        SerieMissingSeasonsMenuItem.CanAsk(Options(quotaRemaining: 0)).Should().BeFalse("the quota is used up");
        SerieMissingSeasonsMenuItem.CanAsk(Options() with { CanRequest = false }).Should().BeFalse("the server says no");
    }

    [Test]
    public void CanAsk_ShouldOfferAFollow_WhenNoSeasonIsLeftToAsk()
    {
        // Every season is on the server or asked: a follow is still something to use.
        SerieMissingSeasonsMenuItem.CanAsk(Options(ExternalSeasonState.Present, rights: MediaRequestRights.SerieWatching)).Should().BeTrue();
        SerieMissingSeasonsMenuItem.CanAsk(Options(ExternalSeasonState.Requested, rights: MediaRequestRights.SerieUpcoming)).Should().BeTrue();
        SerieMissingSeasonsMenuItem.CanAsk(Options(rights: MediaRequestRights.SerieUpcoming)).Should().BeTrue();

        var followed = Options(ExternalSeasonState.Present, rights: MediaRequestRights.SerieWatching) with
        {
            Follows = [new SerieFollowDto { Id = Guid.NewGuid(), Kind = SerieFollowKind.Watching, ExternalId = "95396", Title = "Severance", UserId = Guid.NewGuid() }]
        };
        SerieMissingSeasonsMenuItem.CanAsk(followed).Should().BeFalse("the series already has that follow");
    }

    [Test]
    public void Render_ShouldSayFollow_WhenOnlyAFollowIsLeft()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<SerieMissingSeasonsMenuItem>(parameters => parameters
            .Add(item => item.Options, Options(ExternalSeasonState.Present, rights: MediaRequestRights.SerieWatching)));

        var entry = cut.Find(".serie-missing-seasons-item");
        entry.TextContent.Trim().Should().Be("FollowSerie");
        entry.QuerySelector(".ph-bell-simple").Should().NotBeNull();
    }

    [Test]
    public void Render_ShouldSayRequest_WhenSeasonsAndFollowsAreLeft()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<SerieMissingSeasonsMenuItem>(parameters => parameters
            .Add(item => item.Options, Options(rights: [.. MediaRequestRights.Series])));

        cut.Find(".serie-missing-seasons-item").TextContent.Trim().Should().Be("RequestMissingSeasons");
    }
}
