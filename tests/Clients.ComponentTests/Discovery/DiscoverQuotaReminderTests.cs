using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>The reminder of the quotas next to the tabs of Discover.</summary>
[TestFixture]
public class DiscoverQuotaReminderTests
{
    private static readonly IReadOnlyList<MediaRequestQuotaStatusDto> Quotas =
    [
        new() { MediaType = MediaType.Movie, Limit = 5, Remaining = 3, Days = 7, NextReturnAt = DateTimeOffset.UtcNow.AddDays(2) },
        new() { MediaType = MediaType.Serie, Limit = 4, Remaining = 4, Days = 30 },
        new() { MediaType = MediaType.MusicAlbum, Limit = 10, Remaining = 0, Days = 7, NextReturnAt = DateTimeOffset.UtcNow.AddDays(1) },
        new() { MediaType = MediaType.MusicArtist, Limit = 2, Remaining = 1, Days = 30, NextReturnAt = DateTimeOffset.UtcNow.AddDays(9) }
    ];

    private static IRenderedComponent<DiscoverQuotaReminder> Render(BunitContext ctx, MediaType kind, IReadOnlyList<MediaRequestQuotaStatusDto>? quotas = null) =>
        ctx.Render<DiscoverQuotaReminder>(p => p.Add(r => r.Quotas, quotas ?? Quotas).Add(r => r.Kind, kind));

    [Test]
    public void Render_ShouldShowTheQuotaOfTheTab_WithWhatIsLeftAndWhenMoreComesBack()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.Movie);

        cut.FindAll(".discover-quota__kind").Should().ContainSingle();
        var movies = cut.Find("[data-testid=discover-quota-Movie]");
        movies.TextContent.Should().Contain("LeftMovie").And.Contain("Period").And.Contain("NextReturn");
        var chip = movies.QuerySelector("button.discover-quota__chip")!;
        chip.QuerySelector(".discover-quota__count")!.TextContent.Should().Be("3", "the chip carries what is left alone");
        chip.ClassList.Should().NotContain("discover-quota__chip--empty");
        var detail = movies.QuerySelector("[role=tooltip]")!;
        chip.GetAttribute("aria-describedby").Should().Be(detail.Id, "the chip points at its detail");
        movies.QuerySelector(".k7-progress-bar")!.GetAttribute("style").Should().Contain("width: 60%");
    }

    [Test]
    public void Render_ShouldShowAlbumsAndArtists_OnTheMusicTab()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.MusicAlbum);

        cut.FindAll(".discover-quota__kind").Select(k => k.GetAttribute("data-testid"))
            .Should().Equal("discover-quota-Album", "discover-quota-Artist");
        cut.Find("[data-testid=discover-quota-Album] .k7-progress").ClassList.Should().Contain("discover-quota__bar--empty");
        cut.Find("[data-testid=discover-quota-Album] .discover-quota__chip").ClassList.Should().Contain("discover-quota__chip--empty");
        cut.Find("[data-testid=discover-quota-Artist] .discover-quota__chip").ClassList.Should().NotContain("discover-quota__chip--empty");
    }

    [Test]
    public void Render_ShouldNotSayWhenMoreComesBack_WhenNothingIsUsed()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.Serie);

        cut.Find("[data-testid=discover-quota-Serie]").TextContent.Should().Contain("LeftSerie").And.NotContain("NextReturn");
    }

    [Test]
    public void Render_ShouldShowNothing_WithoutALimitForTheTab()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        Render(ctx, MediaType.Movie, []).Markup.Trim().Should().BeEmpty();
        Render(ctx, MediaType.Serie, [Quotas[0]]).Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Percent_ShouldEmptyAsRequestsAreSent()
    {
        DiscoverQuotaReminder.Percent(Quotas[0]).Should().Be(60);
        DiscoverQuotaReminder.Percent(Quotas[2]).Should().Be(0);
        DiscoverQuotaReminder.Percent(new MediaRequestQuotaStatusDto { Limit = 0 }).Should().Be(0);
    }

    [Test]
    public void DiscoverPage_ShouldShowTheReminder_AndReadItAgainAfterARequest()
    {
        var service = DiscoveryTestSetup.CreateService();
        var before = new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            MovieDiscoverEnabled = true,
            RequestsEnabled = true,
            Quotas = [Quotas[0]]
        };
        var after = before with { Quotas = [Quotas[0] with { Remaining = 2 }] };
        service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(before, after);
        service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
            [new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("1", "Arrival")] }]);
        using var ctx = DiscoveryTestSetup.CreateContext(service);
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid=discover-quota-Movie] .k7-progress-bar").GetAttribute("style").Should().Contain("width: 60%"));

        var card = cut.FindComponent<ExternalTitleCard>();
        cut.InvokeAsync(() => card.Instance.OnRequestChanged.InvokeAsync());

        cut.WaitForAssertion(() => cut.Find("[data-testid=discover-quota-Movie] .k7-progress-bar").GetAttribute("style").Should().Contain("width: 40%"));
    }
}
