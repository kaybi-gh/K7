using System.Globalization;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class StatsChartsTests
{
    private static readonly DateOnly _today = new(2026, 12, 29);

    private static TimeSeriesPointDto Point(int year, int month, int day, double minutes, int plays = 1) =>
        new() { Date = new DateTime(year, month, day), WatchTimeMinutes = minutes, Count = plays };

    [Test]
    public void Build_ShouldFillTheDaysWithoutAnyPlay_WhenThePeriodIsAMonth()
    {
        var buckets = StatsTimeline.Build([Point(2026, 12, 3, 20)], "month", _today);

        buckets[0].Start.Should().Be(new DateOnly(2026, 11, 29));
        buckets[^1].Start.Should().Be(_today);
        buckets.Should().HaveCount(31);
        buckets.Where(b => b.Minutes > 0).Should().ContainSingle(b => b.Start == new DateOnly(2026, 12, 3) && b.Minutes == 20);
    }

    [Test]
    public void Build_ShouldAddUpTheDaysOfAMonth_WhenThePeriodIsAYear()
    {
        var buckets = StatsTimeline.Build([Point(2026, 3, 1, 20), Point(2026, 3, 30, 15, plays: 2)], "year", _today);

        buckets.Should().HaveCount(13);
        buckets.Single(b => b.Start == new DateOnly(2026, 3, 1)).Should().Match<StatsTimeline.Bucket>(b => b.Minutes == 35 && b.Plays == 3);
    }

    [Test]
    public void Build_ShouldGoByYear_WhenPlaysSpanManyYears()
    {
        var buckets = StatsTimeline.Build([Point(2020, 3, 1, 20)], "all", _today);

        buckets.Select(b => b.Start.Year).Should().Equal(2020, 2021, 2022, 2023, 2024, 2025, 2026);
    }

    [Test]
    public void Build_ShouldBeEmpty_WhenTheBoundsAreReversed()
    {
        StatsTimeline.Build([], "custom", _today, new DateOnly(2026, 5, 2), new DateOnly(2026, 5, 1)).Should().BeEmpty();
    }

    [Test]
    public void BarChart_ShouldDrawOneBarPerValue_WithItsValueOnFocus()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7BarChart>(p => p
            .Add(c => c.Bars, [new ChartBar("Mon", 2, "2 plays", "Monday"), new ChartBar("Tue", 4, "4 plays", "Tuesday"), new ChartBar("Wed", 0, "Nothing played")])
            .Add(c => c.LabelEachBar, true)
            .Add(c => c.AriaLabel, "Plays"));

        cut.Find("[role=group]").GetAttribute("aria-label").Should().Be("Plays");
        cut.FindAll(".k7-bar-chart__bar").Should().HaveCount(3);
        cut.FindAll(".focusable").Select(e => e.GetAttribute("aria-label")).Should().Equal("Monday: 2 plays", "Tuesday: 4 plays");
        cut.FindAll("[tabindex='0']").Should().ContainSingle("Tab stops once per chart").Which.TextContent.Should().Contain("4 plays");
    }

    [Test]
    public void ShareBar_ShouldGroupTheSmallestShares()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ShareBar>(p => p
            .Add(c => c.Items, Enumerable.Range(1, 7).Select(i => new ShareItem($"Genre {i}", 8 - i)).ToList())
            .Add(c => c.OthersLabel, "Others"));

        CultureInfo.CurrentCulture = culture;
        cut.Markup.Should().Contain("Genre 1").And.Contain("Others").And.NotContain("Genre 7");
    }

    [Test]
    public void ShareBar_ShouldKeepTheToneOfAnItem_AndShowItsValue()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ShareBar>(p => p
            .Add(c => c.Items, [new ShareItem("Movies", 3, Tone: 2), new ShareItem("Music", 1, Tone: 1)])
            .Add(c => c.ValueText, v => $"{v} plays"));

        var parts = cut.FindAll(".k7-share-bar__track .focusable");
        parts.Should().HaveCount(2);
        parts[0].ClassList.Should().Contain("k7-share-bar__part--2");
        parts[0].GetAttribute("aria-label").Should().StartWith("Movies: 3 plays, 75");
        parts[1].ClassList.Should().Contain("k7-share-bar__part--1");
    }

    [Test]
    public void AreaChart_ShouldGiveEachValueOnHover()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7AreaChart>(p => p
            .Add(c => c.Values, [10d, 50d])
            .Add(c => c.Max, 100d)
            .Add(c => c.Captions, ["10:00", "10:05"])
            .Add(c => c.ValueText, v => $"{v}%")
            .Add(c => c.AriaLabel, "Processor"));

        cut.FindAll(".k7-chart-tip").Select(t => t.TextContent).Should().SatisfyRespectively(
            first => first.Should().Contain("10%").And.Contain("10:00"),
            second => second.Should().Contain("50%").And.Contain("10:05"));
    }

    [TestCase(CardHoverStyle.Zoom, "stats-cover--hover-zoom")]
    [TestCase(CardHoverStyle.Lift, "stats-cover--hover-lift")]
    public void CoverGrid_ShouldFollowTheHoverStyleOfTheCards(CardHoverStyle hover, string expected)
    {
        using var ctx = new BunitContext();
        var styles = new MediaCardStyleContext(new MediaCardPreferencesDto { Default = new MediaCardStyleDto { Hover = hover } });

        var cut = ctx.Render<StatsCoverGrid>(p => p
            .Add(c => c.Items, [new StatsCover("Jane Doe", "2 movies", null, "/persons/1")])
            .Add(c => c.Shape, StatsCoverShape.Round)
            .AddCascadingValue(styles));

        cut.Find("a.stats-cover").ClassList.Should().Contain(expected);
    }
}
