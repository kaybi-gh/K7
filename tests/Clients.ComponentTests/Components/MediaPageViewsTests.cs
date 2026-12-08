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
    public void AlbumView_ShouldShowTheSkeleton_WhileTheAlbumIsRead()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<AlbumPageView>(parameters => parameters.Add(view => view.Loading, true));

        cut.Find(".album-detail-page--skeleton[aria-busy='true']").Should().NotBeNull();
        cut.FindAll("[data-testid='album-title']").Should().BeEmpty();
        ctx.Services.GetRequiredService<ISpatialNavService>().DidNotReceive().FocusFirstAsync(Arg.Any<string>());
    }

    [Test]
    public void AlbumView_ShouldNameTheAlbumInTheHeadingOfThePage_WithWhatThePageGives()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<AlbumPageView>(parameters => parameters
            .Add(view => view.Class, "external-album")
            .Add(view => view.TypeLabel, "EP")
            .Add(view => view.Title, "Long Takes")
            .Add(view => view.Year, 2019)
            .Add(view => view.Artists, "<a class=\"album-artist-link\">Nightfall</a>")
            .Add(view => view.Facts, "<span>3 tracks</span>")
            .Add(view => view.Details, "<p class=\"detail\">Detail</p>")
            .Add(view => view.Actions, "<button class=\"focusable ask\">Ask</button>")
            .Add(view => view.ChildContent, "<table class=\"tracks\"></table>"));

        cut.Find(".album-detail-page.external-album").Should().NotBeNull();
        cut.Find("h1[data-testid='album-title']").TextContent.Should().Contain("Long Takes").And.Contain("(2019)");
        cut.Find(".album-type-label").TextContent.Should().Be("EP");
        cut.Find(".album-artists .album-artist-link").TextContent.Should().Be("Nightfall");
        cut.Find("[data-testid='album-meta']").TextContent.Should().Contain("3 tracks");
        cut.Find(".album-header-info .detail").Should().NotBeNull();
        cut.Find(".album-actions[data-tv-scroll-zone='actions'] .ask").Should().NotBeNull();
        cut.Find(".album-tracklist .tracks").Should().NotBeNull();
        cut.Find(".album-detail-cover-placeholder").Should().NotBeNull("an album without a cover still has its place");
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync(FocusTarget);
    }
}
