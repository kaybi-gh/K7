using K7.Shared.Enums;
using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

/// <summary>The frames the pages of the catalog and the pages outside it share.</summary>
[TestFixture]
public class MediaPageViewsTests
{
    private const string FocusTarget =
        "[data-tv-scroll-zone='actions'] [data-initial-focus], [data-tv-scroll-zone='actions'] .focusable";

    private static BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(Substitute.For<IDiscoveryService>());

    [Test]
    public void HeroView_ShouldShowTheSkeleton_ThenWhatThePageGives_WhenThereIsNoSuchTitle()
    {
        using var ctx = CreateContext();

        var loading = ctx.Render<MediaHeroPageView>(parameters => parameters.Add(view => view.Loading, true));
        loading.Find("[aria-busy='true']").Should().NotBeNull();
        loading.FindAll("[data-testid='media-hero-name']").Should().BeEmpty();

        var missing = ctx.Render<MediaHeroPageView>(parameters => parameters
            .Add(view => view.Missing, true)
            .Add(view => view.MissingContent, "<p class=\"nothing\">Nothing</p>"));
        missing.Find("[data-testid='media-hero-missing'] .nothing").TextContent.Should().Be("Nothing");
    }

    [Test]
    public void HeroView_ShouldNameTheTitleInTheHeadingOfThePage_WithItsZones()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaHeroPageView>(parameters => parameters
            .Add(view => view.Title, "Nightfall")
            .Add(view => view.Note, "Not here")
            .Add(view => view.NoteTestId, "note")
            .Add(view => view.Tagline, "Slow and bright")
            .Add(view => view.Facts, "<span class=\"fact\">2009</span>")
            .Add(view => view.Actions, "<button class=\"focusable play\">Play</button>")
            .Add(view => view.AfterActions, "<p class=\"after\">After</p>")
            .Add(view => view.HasBelowContent, true)
            .Add(view => view.ChildContent, "<div class=\"rows\">Rows</div>"));

        cut.Find("h1[data-testid='media-hero-name']").TextContent.Should().Be("Nightfall");
        cut.Find(".movie-meta .fact").TextContent.Should().Be("2009");
        cut.Find("[data-testid='note']").TextContent.Should().Contain("Not here");
        cut.Find(".movie-tagline").TextContent.Should().Be("Slow and bright");
        cut.Find("[data-tv-scroll-zone='actions'] .play").Should().NotBeNull();
        cut.Find(".movie-hero-copy .after").Should().NotBeNull();
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeTrue();
        cut.Find("[data-tv-scroll-zone='below'] .rows").TextContent.Should().Be("Rows");
        ctx.JSInterop.Invocations["K7.TvDetailScroll.init"].Should().NotBeEmpty();
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync(FocusTarget);
    }

    [Test]
    public void HeroView_ShouldHaveNoZoneBelow_WhenThePageHasNoRows()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaHeroPageView>(parameters => parameters.Add(view => view.Title, "Nightfall"));

        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeFalse();
        cut.FindAll("[data-tv-scroll-zone='below']").Should().BeEmpty();
        cut.FindAll(".media-hero-scroll-hint").Should().BeEmpty();
    }

    [Test]
    public void HeroView_ShouldOpenTheWholeOverview_WhenItIsClickedOrEntered()
    {
        using var ctx = CreateContext();
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();

        var cut = ctx.Render<MediaHeroPageView>(parameters => parameters
            .Add(view => view.Title, "Nightfall")
            .Add(view => view.Overview, "A duo from Lyon."));

        cut.Find("[data-testid='media-hero-overview']").Click();
        cut.Find("[data-testid='media-hero-overview']").KeyDown("Enter");
        cut.Find("[data-testid='media-hero-overview']").KeyDown("Tab");

        dialogs.Received(2).ShowAsync<OverviewDialog>(
            "Nightfall",
            Arg.Is<K7DialogParameters>(given => (string?)given["ContentText"] == "A duo from Lyon."),
            Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void HeroView_ShouldHideTheTaglineAndTheOverview_WhenThePageNeedsTheRoom()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaHeroPageView>(parameters => parameters
            .Add(view => view.Title, "Nightfall")
            .Add(view => view.Tagline, "Slow and bright")
            .Add(view => view.Overview, "A duo from Lyon.")
            .Add(view => view.TextHidden, true));

        cut.FindAll(".movie-tagline").Should().BeEmpty();
        cut.FindAll("[data-testid='media-hero-overview']").Should().BeEmpty();
    }

    [Test]
    public void ListView_ShouldShowTheSkeleton_WhileThePageIsRead()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<ListPageView>(parameters => parameters
            .Add(view => view.Kind, MediaPageKind.Album)
            .Add(view => view.Loading, true));

        cut.Find(".list-page[aria-busy='true']").Should().NotBeNull();
        cut.FindAll("[data-testid='list-page-title'], .list-page-bar").Should().BeEmpty();
        ctx.Services.GetRequiredService<ISpatialNavService>().DidNotReceive().FocusFirstAsync(Arg.Any<string>());
    }

    [TestCase(MediaPageKind.Album, 2, 1)]
    [TestCase(MediaPageKind.Playlist, 2, 0)]
    [TestCase(MediaPageKind.Season, 1, 0)]
    public void ListViewSkeleton_ShouldHaveTheBoxesOfTheLoadedHeader(MediaPageKind kind, int buttons, int artists)
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<ListPageView>(parameters => parameters
            .Add(view => view.Kind, kind)
            .Add(view => view.Loading, true));

        cut.FindAll(".list-page-title, .list-page-facts").Should().HaveCount(2);
        cut.FindAll(".list-page-subtitle").Should().HaveCount(artists);
        cut.FindAll(".list-page-actions-main > *").Should().HaveCount(buttons);
        cut.FindAll("h1, .focusable:not(.k7-back-btn)").Should().BeEmpty("nothing of it can be read or focused");
    }

    [Test]
    public void ListView_ShouldNameThePageInItsHeading_WithWhatThePageGives()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<ListPageView>(parameters => parameters
            .Add(view => view.Kind, MediaPageKind.Album)
            .Add(view => view.Class, "external-album")
            .Add(view => view.Title, "Long Takes")
            .Add(view => view.BarSubtitle, "Nightfall")
            .Add(view => view.Cover, "<i class=\"cover\"></i>")
            .Add(view => view.Subtitle, "<a>Nightfall</a>")
            .Add(view => view.Facts, "3 tracks")
            .Add(view => view.Details, "<p class=\"detail\">Detail</p>")
            .Add(view => view.PrimaryActions, "<button class=\"focusable ask\">Ask</button>")
            .Add(view => view.BarActions, "<button class=\"bar-ask\">Ask</button>")
            .Add(view => view.ChildContent, "<div class=\"tracks\"></div>"));

        cut.Find(".list-page.external-album").Should().NotBeNull();
        cut.Find("h1[data-testid='list-page-title']").TextContent.Should().Be("Long Takes");
        cut.Find(".list-page-subtitle a").TextContent.Should().Be("Nightfall");
        cut.Find("[data-testid='list-page-facts']").TextContent.Should().Be("3 tracks");
        cut.Find(".list-page-info .detail").Should().NotBeNull();
        cut.Find(".list-page-actions[data-tv-scroll-zone='actions'] .ask").Should().NotBeNull();
        cut.Find(".list-page-body .tracks").Should().NotBeNull();
        cut.Find("[data-testid='list-page-bar']").TextContent.Should().Contain("Long Takes").And.Contain("Nightfall");
        cut.FindAll("[data-testid='list-page-bar'] .bar-ask").Should().ContainSingle();
        cut.FindAll(".cover").Should().HaveCount(2, "the reduced bar shows the cover too");
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync(FocusTarget);
    }

    [TestCase(MediaPageKind.Album, "list-page--simple")]
    [TestCase(MediaPageKind.Collection, "list-page--fade")]
    public void ListView_ShouldTakeTheBuiltInHeaderOfItsKind_WhenNothingIsSet(MediaPageKind kind, string expected)
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<ListPageView>(parameters => parameters
            .Add(view => view.Kind, kind)
            .Add(view => view.Title, "Long Takes"));

        cut.Find(".list-page").ClassList.Should().Contain(expected);
    }
}
