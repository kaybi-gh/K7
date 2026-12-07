using System.Globalization;
using ApexCharts;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class DiscoveryStatsSectionTests
{
    private BunitContext _ctx = null!;
    private IServerInfoService _server = null!;
    private CultureInfo _culture = null!;

    [SetUp]
    public void SetUp()
    {
        _culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        _server = Substitute.For<IServerInfoService>();
        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddSingleton(_server);
        _ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(KeyLocalizer<>));

        // The chart draws through JavaScript: here it only has to be there or not.
        _ctx.ComponentFactories.AddStub<ApexChart<ChartDataPoint>>("<div class=\"stub-chart\"></div>");
    }

    [TearDown]
    public void TearDown()
    {
        _ctx.Dispose();
        CultureInfo.CurrentCulture = _culture;
    }

    private void SetOwn(DiscoveryStatsDto? stats) =>
        _server.GetDiscoveryStatsAsync(Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(stats);

    private void SetServer(DiscoveryStatsDto? stats) =>
        _server.GetAdminDiscoveryStatsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(stats);

    private static DiscoveryStatsDto Stats(bool requests = true, bool watchlist = true) => new()
    {
        RequestsShown = requests,
        WatchlistShown = watchlist,
        TotalRequests = 9,
        RequestsByStatus =
        [
            new DiscoveryStatusCountDto(MediaRequestStatus.Available, 5),
            new DiscoveryStatusCountDto(MediaRequestStatus.Pending, 4)
        ],
        MovieRequests = 6,
        SerieRequests = 3,
        AvailableRequests = 5,
        AutomaticRequests = 4,
        ManualRequests = 2,
        AverageHoursToAvailable = 36,
        RequestsOverTime =
        [
            new DiscoveryStatsPointDto(new DateOnly(2026, 5, 30), 4),
            new DiscoveryStatsPointDto(new DateOnly(2026, 5, 31), 0),
            new DiscoveryStatsPointDto(new DateOnly(2026, 6, 1), 5)
        ],
        TopRequesters = [new DiscoveryRequesterCountDto(Guid.NewGuid(), "Ada", 7)],
        MostWanted =
        [
            new DiscoveryWantedTitleDto { MediaType = MediaType.Serie, ExternalId = "95396", Title = "Severance", ReleaseYear = 2022, UserCount = 3 }
        ],
        WatchlistTitles = 23,
        WatchlistInCatalog = 7
    };

    private static string Kpi(IRenderedComponent<DiscoveryStatsSection> cut, string testId) =>
        cut.Find($"[data-testid='{testId}'] h4").TextContent.Trim();

    private static List<string> TableTitles(IRenderedComponent<DiscoveryStatsSection> cut) =>
        cut.FindAll(".stats-top-grid h6").Select(h => h.TextContent.Trim()).ToList();

    [Test]
    public void Render_ShouldShowTheFiguresOfTheAccount_WithoutTheServerRankings()
    {
        SetOwn(Stats());

        var cut = _ctx.Render<DiscoveryStatsSection>();

        Kpi(cut, "discovery-stats-requests").Should().Be("9");
        Kpi(cut, "discovery-stats-available").Should().Be("5");
        Kpi(cut, "discovery-stats-delay").Should().Be("1.5 days");
        Kpi(cut, "discovery-stats-watchlist").Should().Be("23");
        Kpi(cut, "discovery-stats-watchlist-available").Should().Be("7");
        cut.Find("[data-testid='discovery-stats-watchlist']").TextContent.Should().Contain("WatchlistTitles").And.NotContain("WatchlistTitlesServer");
        TableTitles(cut).Should().Equal("ByStatus", "ByType");
        cut.FindAll(".stub-chart").Should().HaveCount(1);
        cut.Markup.Should().Contain("StatusAvailable").And.Contain("StatusPending").And.Contain("Movies").And.Contain("Series");
    }

    [Test]
    public void Render_ShouldAddHandlingRequestersAndWantedTitles_ForAnAdministrator()
    {
        SetServer(Stats());

        var cut = _ctx.Render<DiscoveryStatsSection>(p => p.Add(c => c.Admin, true));

        TableTitles(cut).Should().Equal("ByStatus", "ByType", "ByHandling", "TopRequesters", "MostWanted");
        cut.Markup.Should().Contain("HandledAutomatically").And.Contain("HandledByHand").And.Contain("Ada").And.Contain("Severance (2022)");
        cut.Find("[data-testid='discovery-stats-watchlist']").TextContent.Should().Contain("WatchlistTitlesServer");
        _server.DidNotReceiveWithAnyArgs().GetDiscoveryStatsAsync();
    }

    [Test]
    public void Render_ShouldOpenTheTitleOutsideTheCatalog_WhenAWantedTitleIsPressed()
    {
        SetServer(Stats());
        var cut = _ctx.Render<DiscoveryStatsSection>(p => p.Add(c => c.Admin, true));

        cut.Find("tr.stats-table-row--link").Click();

        _ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/discover/series/95396");
    }

    [Test]
    public void Render_ShouldShowTheDelayInHours_UnderADay()
    {
        SetOwn(Stats() with { AverageHoursToAvailable = 5.5 });

        var cut = _ctx.Render<DiscoveryStatsSection>();

        Kpi(cut, "discovery-stats-delay").Should().Be("5.5 hours");
    }

    [Test]
    public void Render_ShouldLeaveOutTheDelayAndTheCurve_WhenThereIsNothingToDraw()
    {
        SetOwn(Stats() with { AverageHoursToAvailable = null, RequestsOverTime = [] });

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.FindAll("[data-testid='discovery-stats-delay']").Should().BeEmpty();
        cut.FindAll(".stub-chart").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowOnlyTheWatchlist_WhenRequestsAreOff()
    {
        SetOwn(Stats(requests: false));

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.FindAll("[data-testid='discovery-stats-requests']").Should().BeEmpty();
        cut.FindAll(".stats-top-grid").Should().BeEmpty();
        cut.FindAll(".stub-chart").Should().BeEmpty();
        Kpi(cut, "discovery-stats-watchlist").Should().Be("23");
    }

    [Test]
    public void Render_ShouldShowOnlyTheRequests_WhenTheWatchlistIsOff()
    {
        SetOwn(Stats(watchlist: false));

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.FindAll("[data-testid='discovery-stats-watchlist']").Should().BeEmpty();
        Kpi(cut, "discovery-stats-requests").Should().Be("9");
    }

    [Test]
    public void Render_ShouldShowNothing_WhenBothFeaturesAreOff()
    {
        SetOwn(Stats(requests: false, watchlist: false));

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheServerGivesNoFigures()
    {
        SetOwn(null);

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheServerCannotBeReached()
    {
        _server.GetDiscoveryStatsAsync(Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns<Task<DiscoveryStatsDto?>>(_ => throw new HttpRequestException("down"));

        var cut = _ctx.Render<DiscoveryStatsSection>();

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldAskAgain_WhenThePeriodOrTheAccountChanges_AndOnlyThen()
    {
        SetServer(Stats());
        var userId = Guid.NewGuid();
        var from = new DateTime(2026, 5, 1);
        var to = new DateTime(2026, 5, 31);

        var cut = _ctx.Render<DiscoveryStatsSection>(p => p.Add(c => c.Admin, true).Add(c => c.Period, "week"));
        cut.Render(p => p.Add(c => c.Admin, true).Add(c => c.Period, "week"));
        cut.Render(p => p
            .Add(c => c.Admin, true)
            .Add(c => c.Period, "custom")
            .Add(c => c.UserId, userId)
            .Add(c => c.From, from)
            .Add(c => c.To, to));

        _server.Received(1).GetAdminDiscoveryStatsAsync("week", null, null, null, Arg.Any<CancellationToken>());
        _server.Received(1).GetAdminDiscoveryStatsAsync("custom", userId, from, to, Arg.Any<CancellationToken>());
        _server.ReceivedWithAnyArgs(2).GetAdminDiscoveryStatsAsync();
    }

    /// <summary>Texts read as their keys, except the delay that carries its figure.</summary>
    private sealed class KeyLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name switch
        {
            "DelayHours" => "{0} hours",
            "DelayDays" => "{0} days",
            _ => name
        });

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
