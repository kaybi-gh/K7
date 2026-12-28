using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class WatchStatsReportTests
{
    private static readonly Guid _personId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid _movieGroupId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private BunitContext _ctx = null!;
    private CultureInfo _culture = null!;
    private CultureInfo _uiCulture = null!;

    [SetUp]
    public void SetUp()
    {
        _culture = CultureInfo.CurrentCulture;
        _uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        var libraries = Substitute.For<ILibraryService>();
        libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns([new LibraryGroupDto { Id = _movieGroupId, Title = "Movies", MediaType = LibraryMediaType.Movie }]);

        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _ctx.Services.AddSingleton(libraries);
        _ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
    }

    [TearDown]
    public void TearDown()
    {
        _ctx.Dispose();
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }

    private static WatchStatsDto Stats() => new()
    {
        TotalPlays = 23,
        UniqueItemsPlayed = 18,
        TotalWatchTimeMinutes = 156,
        PreviousWatchTimeMinutes = 116,
        TopItems = [new TopItemDto { Id = Guid.NewGuid(), Name = "Sintel", MediaType = "Movie", PlayCount = 3 }],
        TopDirectors = [new TitleCountStatDto { Id = _personId, Name = "Jane Doe", TitleCount = 2 }],
        TopStudios = [new TitleCountStatDto { Id = Guid.NewGuid(), Name = "A24", TitleCount = 1 }],
        TopDecades = [new TitleCountStatDto { Name = "1990", TitleCount = 3 }],
        PlaybackDetails = new PlaybackDetailsStatsDto
        {
            PlaybackDecisions = [new LabelCountDto { Label = "Direct", Count = 3 }, new LabelCountDto { Label = "Transcode", Count = 1 }]
        }
    };

    private IRenderedComponent<WatchStatsReport> Render(WatchStatsDto stats, string mediaType = "", bool admin = false) =>
        _ctx.Render<WatchStatsReport>(p => p.Add(c => c.Stats, stats).Add(c => c.MediaType, mediaType).Add(c => c.Admin, admin));

    private static List<string> Titles(IRenderedComponent<WatchStatsReport> cut) =>
        cut.FindAll(".stats-section__title").Select(t => t.FirstChild!.TextContent.Trim()).ToList();

    [Test]
    public void Render_ShouldShowTheTimeTheTrendAndTheCounts()
    {
        var cut = Render(Stats());

        cut.Find("[data-testid='stats-total'] strong").TextContent.Should().Be("2 h 36");
        cut.Find("[data-testid='stats-trend']").TextContent.Trim().Should().Be("40 min more than the month before");
        cut.Find("[data-testid='stats-summary']").TextContent.Should().Be("23 plays, 18 different titles");
    }

    [TestCase(null)]
    [TestCase(156)]
    public void Render_ShouldLeaveOutTheTrend_WhenThereIsNothingToCompare(int? previous)
    {
        var cut = Render(Stats() with { PreviousWatchTimeMinutes = previous });

        cut.FindAll("[data-testid='stats-trend']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldKeepTheCreditsForTheMovies()
    {
        Titles(Render(Stats())).Should().Equal("Most played", "Playback");
        Titles(Render(Stats(), "Movie")).Should().Equal("Movies", "Directors", "Decades", "Studios", "Playback");
    }

    [Test]
    public void Render_ShouldLinkPeopleAndStudios_AndNotDecades()
    {
        var cut = Render(Stats(), "Movie");

        var links = cut.FindAll("a.stats-bar-list__row--link").Select(a => a.GetAttribute("href")!).ToList();
        links.Should().HaveCount(2);
        links[0].Should().Be($"/persons/{_personId}");
        links[1].Should().Be(LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(_movieGroupId, studio: "A24"));
    }

    [Test]
    public void Render_ShouldSayHowMuchIsPlayedWithoutConversion()
    {
        Render(Stats()).Markup.Should().Contain(0.75.ToString("P0", CultureInfo.CurrentCulture) + " without conversion").And.Contain("Converted");
    }

    [Test]
    public void Render_ShouldFallBackOnTheHours_WhenTheServerSendsNoMinutes()
    {
        var cut = Render(Stats() with { TotalWatchTimeMinutes = 0, TotalWatchTimeHours = 1.5 });

        cut.Find("[data-testid='stats-total'] strong").TextContent.Should().Be("1 h 30");
    }

    [Test]
    public void Render_ShouldNameTheAccounts_ForAnAdministrator()
    {
        var stats = Stats() with { TopUsers = [new UserStatDto { UserId = Guid.NewGuid(), Name = "Ada", PlayCount = 4, WatchTimeMinutes = 61 }] };

        var cut = Render(stats, admin: true);

        Titles(cut)[0].Should().Be("Who watches and listens");
        cut.Markup.Should().Contain("Ada").And.Contain("1 h 01, 4 plays");
    }

    [Test]
    public void Render_ShouldShowAnEmptyState_WhenNothingWasPlayed()
    {
        var cut = Render(new WatchStatsDto());

        cut.Markup.Should().Contain("Nothing played over this period");
        Titles(cut).Should().BeEmpty();
    }

    [TestCase("month", "&period=month")]
    [TestCase("all", "")]
    [TestCase("custom", "&period=custom&from=2026-12-01&to=2026-12-15")]
    public void Render_ShouldOpenTheHistoryOfAnAccount_OverTheSamePeriod(string period, string expected)
    {
        var id = Guid.NewGuid();
        var stats = Stats() with { TopUsers = [new UserStatDto { UserId = id, Name = "Ada", PlayCount = 4, WatchTimeMinutes = 61 }] };

        var cut = _ctx.Render<WatchStatsReport>(p => p
            .Add(c => c.Stats, stats)
            .Add(c => c.Period, period)
            .Add(c => c.From, new DateOnly(2026, 12, 1))
            .Add(c => c.To, new DateOnly(2026, 12, 15))
            .Add(c => c.Admin, true));

        cut.FindAll("a.stats-bar-list__row").Select(a => a.GetAttribute("href"))
            .Should().Contain($"/admin/playback-history?userId={id}{expected}");
    }
}
