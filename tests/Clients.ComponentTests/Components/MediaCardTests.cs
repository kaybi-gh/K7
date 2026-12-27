using K7.Clients.ComponentTests.Discovery;
using System.Reflection;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MediaCardTests
{
    [Test]
    public void RenderState_ShouldCoverEveryParameter_WhenParametersAreAdded()
    {
        // ShouldRender skips a parent re-render when RenderState is unchanged: a parameter left
        // out of it would stop reaching the screen after the first render.
        var renderState = typeof(MediaCard).GetNestedType("RenderState", BindingFlags.NonPublic);
        renderState.Should().NotBeNull();
        var captured = renderState!.GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        var missing = typeof(MediaCard)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<ParameterAttribute>() is not null)
            // Arbitrary child content cannot be compared: ShouldRender always renders with it.
            .Where(p => p.Name != nameof(MediaCard.CoverContent))
            .Select(p => p.PropertyType == typeof(EventCallback) && p.Name.StartsWith("On", StringComparison.Ordinal)
                ? "Has" + p.Name[2..]
                : p.Name)
            .Where(name => !captured.Contains(name))
            .ToList();

        missing.Should().BeEmpty("every MediaCard parameter must be part of RenderState");
    }

    [Test]
    public void ParentRerender_ShouldSkipCardRender_WhenOnlyCallbacksChanged()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Poster,
            MediaType = MediaType.Movie,
            Title = "Test Movie"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OnFocused, () => { }));
        // The first parameter pass after the initial render records the displayed state.
        cut.Render(p => p.Add(c => c.OnFocused, () => { }));
        var renders = cut.RenderCount;

        cut.Render(p => p.Add(c => c.OnFocused, () => { }));
        cut.Render(p => p.Add(c => c.OnFocused, () => { }));

        cut.RenderCount.Should().Be(renders);
    }

    [Test]
    public void ParentRerender_ShouldRenderCard_WhenModelWasPatchedInPlace()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Poster,
            MediaType = MediaType.Movie,
            Title = "Test Movie"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.ProgressEnabled, true));
        cut.Render(p => p.Add(c => c.Model, model));
        var renders = cut.RenderCount;

        model.Progress = 42;
        cut.Render(p => p.Add(c => c.Model, model));

        cut.RenderCount.Should().BeGreaterThan(renders);
    }

    [Test]
    public void Render_ShouldDisplayAdditionalInformations_InFooter()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Poster,
            MediaType = MediaType.Movie,
            Title = "Test Movie",
            AdditionalInformations = "2010"
        };

        // Act
        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.FooterVisible, true));

        // Assert
        cut.Find(".media-card-subtitle").TextContent.Should().Be("2010");
        cut.FindAll("a.media-card-subtitle-link").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldLinkSubtitle_WhenSubtitleHrefIsSet()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Cover,
            MediaType = MediaType.MusicAlbum,
            Title = "Discovery",
            AdditionalInformations = "Daft Punk",
            SubtitleHref = "/music/artists/1"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.FooterVisible, true));

        var link = cut.Find("a.media-card-subtitle-link");
        link.TextContent.Should().Be("Daft Punk");
        link.GetAttribute("href").Should().Be("/music/artists/1");
        link.GetAttribute("tabindex").Should().Be("-1");
    }

    [Test]
    public void Render_ShouldLinkTitle_WhenTitleHrefDiffersFromCard()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Episode,
            MediaType = MediaType.SerieEpisode,
            Title = "Breaking Bad",
            AdditionalInformations = "S04E01",
            TitleHref = "/series/1"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Href, "/series/1/seasons/4#ep-1")
            .Add(c => c.FooterVisible, true));

        var link = cut.Find("a.media-card-title-link");
        link.TextContent.Should().Be("Breaking Bad");
        link.GetAttribute("href").Should().Be("/series/1");
        link.GetAttribute("tabindex").Should().Be("-1");
        cut.FindAll("a.media-card-subtitle-link").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldLinkTitle_WhenItMatchesCardHref()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Serie,
            MediaType = MediaType.Serie,
            Title = "Breaking Bad"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Href, "/series/1")
            .Add(c => c.FooterVisible, true));

        var link = cut.Find("a.media-card-title-link");
        link.TextContent.Should().Be("Breaking Bad");
        link.GetAttribute("href").Should().Be("/series/1");
        link.GetAttribute("tabindex").Should().Be("-1");
    }

    [Test]
    public void Render_ShouldFormatSeasonLabel_WhenSubtitleIsEmpty()
    {
        using var ctx = CreateContext();
        var model = new MediaCardViewModel
        {
            Id = Guid.NewGuid().ToString(),
            Kind = MediaCardKind.Season,
            MediaType = MediaType.SerieSeason,
            Title = "Breaking Bad",
            SeasonNumber = 2
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.FooterVisible, true));

        cut.Find(".media-card-subtitle").TextContent.Should().Be("Season 2");
        cut.FindAll(".media-card-title, .media-card-subtitle").Should().HaveCount(2);
    }

    [Test]
    public async Task Render_ShouldShowRelatedMenuItem_WhenLinkDiffersFromCardHref()
    {
        using var ctx = CreateContext();
        var model = CreateModel() with
        {
            RelatedLinks = [new MediaCardRelatedLink(MediaCardRelatedKind.Artist, "/music/artists/1", "Nova")]
        };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/music/albums/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());
        cut.Find(".media-go-to-menu").Click();

        cut.FindAll(".k7-menu-panel-body .k7-menu-item").Should()
            .ContainSingle(item => item.TextContent.Contains("Artist") && item.TextContent.Contains("Nova"));
    }

    [Test]
    public async Task Render_ShouldHideRelatedMenuItem_WhenLinkMatchesCardHref()
    {
        using var ctx = CreateContext();
        var model = CreateModel() with
        {
            Kind = MediaCardKind.Serie,
            MediaType = MediaType.Serie,
            RelatedLinks = [new MediaCardRelatedLink(MediaCardRelatedKind.Series, "/series/1")]
        };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/series/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());

        // A series plays its episode to watch next. Without a parent page, its own is a plain entry.
        cut.FindAll(".k7-menu-item-text").Select(item => item.TextContent.Trim()).Should().Equal("Play", "Open");
    }

    [Test]
    public async Task Render_ShouldOfferAlbumPlaybackThenArtistLink_WhenCardIsAnAlbum()
    {
        using var ctx = CreateContext();
        var model = CreateModel() with
        {
            Kind = MediaCardKind.Cover,
            MediaType = MediaType.MusicAlbum,
            RelatedLinks = [new MediaCardRelatedLink(MediaCardRelatedKind.Artist, "/music/artists/1")]
        };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/music/albums/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());

        cut.FindAll(".k7-menu-item-text").Select(item => item.TextContent.Trim())
            .Should().StartWith(new[] { "PlayAlbum", "GoTo" });
    }

    [Test]
    public async Task Render_ShouldOnlyOpenThePage_WhenCardIsAnArtist()
    {
        using var ctx = CreateContext();
        var model = CreateModel() with { Kind = MediaCardKind.Cover, MediaType = MediaType.MusicArtist };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/music/artists/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());

        cut.Find(".k7-menu-item--primary").TextContent.Should().Contain("Open");
    }

    [Test]
    public async Task Render_ShouldOfferResumeAndStartOver_WhenMovieIsInProgress()
    {
        using var ctx = CreateContext();
        var model = CreateModel() with { MediaType = MediaType.Movie, Progress = 40 };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/movies/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());

        cut.FindAll(".k7-menu-item-text").Select(item => item.TextContent.Trim())
            .Should().Equal("Resume", "Open");
        cut.Find(".k7-menu-split .k7-menu-item--primary").TextContent.Should().Contain("Resume");
        cut.Find(".k7-menu-split .k7-menu-action").GetAttribute("aria-label").Should().Be("PlayFromStart");
    }

    [TestCase(MediaType.Serie, "ContinueSeries")]
    [TestCase(MediaType.SerieSeason, "ContinueSeason")]
    public async Task Render_ShouldOfferToContinue_WhenASeriesOrASeasonIsInProgress(MediaType type, string expected)
    {
        using var ctx = CreateContext();
        var model = CreateModel() with { Kind = MediaCardKind.Serie, MediaType = type, Progress = 40 };

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/series/1"));
        await cut.InvokeAsync(() => cut.Find(".media-card-menu-trigger").Click());

        cut.Find(".k7-menu-item--primary").TextContent.Trim().Should().Be(expected);
        cut.FindAll(".k7-menu-split .k7-menu-action").Should().BeEmpty("only a single media starts over");
    }

    [TestCase(MediaCardVariant.Backdrop, "https://localhost/backdrop.jpg")]
    [TestCase(MediaCardVariant.Poster, "https://localhost/poster.jpg")]
    public void Render_ShouldShowTheLandscapePicture_OnlyOnAWideCard(MediaCardVariant variant, string expected)
    {
        using var ctx = CreateContext();
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        var model = new MediaCardViewModel
        {
            Id = "1",
            Title = "Dune",
            PictureUrl = "https://localhost/poster.jpg",
            LandscapeUrl = "https://localhost/backdrop.jpg"
        };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Variant, variant));

        cut.Markup.Should().Contain(expected);
    }

    [Test]
    public void Render_ShouldKeepThePoster_WhenAWideCardHasNoLandscapePicture()
    {
        using var ctx = CreateContext();
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        var model = new MediaCardViewModel { Id = "1", Title = "Dune", PictureUrl = "https://localhost/poster.jpg" };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Variant, MediaCardVariant.Backdrop));

        cut.Markup.Should().Contain("https://localhost/poster.jpg");
    }

    private static readonly MediaCardViewModel _styledMovie = new()
    {
        Id = "1",
        Title = "Dune",
        MediaType = MediaType.Movie,
        AdditionalInformations = "Denis Villeneuve",
        ReleaseYear = 2021,
        ContentRating = "PG-13"
    };

    private static IRenderedComponent<MediaCard> RenderStyled(BunitContext ctx, MediaCardStyleDto style) =>
        ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, _styledMovie)
            .Add(c => c.FooterVisible, true)
            .AddCascadingValue(new MediaCardStyleContext(new MediaCardPreferencesDto { Default = style })));

    [Test]
    public void Render_ShouldAddADetailsLine_WhenDetailsGoUnderTheCard()
    {
        using var ctx = CreateContext();

        var cut = RenderStyled(ctx, new MediaCardStyleDto
        {
            Details = [CardDetailField.ContentRating, CardDetailField.Year]
        });

        cut.Find(".media-card-details").TextContent.Should().Be($"2021{MediaCardDetails.Separator}PG-13");
        cut.FindAll(".media-card-badges").Should().BeEmpty();
    }

    [TestCase(CardDetailPlacement.Overlay, false)]
    [TestCase(CardDetailPlacement.Hover, true)]
    public void Render_ShouldShowDetailsAsBadges_WhenTheyGoOnTheArtwork(CardDetailPlacement placement, bool onHover)
    {
        using var ctx = CreateContext();

        var cut = RenderStyled(ctx, new MediaCardStyleDto
        {
            Details = [CardDetailField.Year, CardDetailField.ContentRating],
            DetailsPlacement = placement
        });

        cut.FindAll(".media-card-badge").Select(b => b.TextContent).Should().Equal("2021", "PG-13");
        cut.Find(".media-card-badges").ClassList.Contains("media-card-badges--hover").Should().Be(onHover);
        cut.FindAll(".media-card-details").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldStackTheTimeLeftWithTheBadges_WhenACardInProgressHasBadges()
    {
        using var ctx = CreateContext();
        var inProgress = _styledMovie with { Progress = 40, RuntimeMinutes = 100 };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, inProgress)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.ProgressEnabled, true)
            .Add(c => c.Href, "/movies/1")
            .AddCascadingValue(new MediaCardStyleContext(new MediaCardPreferencesDto
            {
                Default = { Details = [CardDetailField.Year], DetailsPlacement = CardDetailPlacement.Overlay }
            })));

        // One label only: inside the badge stack, not the separate overlay label that would cover the badges.
        cut.FindAll(".media-card-badges .media-card-badges-progress").Should().ContainSingle();
        cut.FindAll(".media-card-overlay-progress").Should().BeEmpty();
        cut.FindAll(".media-card-badges > .media-card-badge").Select(b => b.TextContent).Should().Equal("2021");
    }

    [Test]
    public void Render_ShouldKeepTheTimeLeftInTheOverlay_WhenThereAreNoBadges()
    {
        using var ctx = CreateContext();
        var inProgress = _styledMovie with { Progress = 40, RuntimeMinutes = 100 };

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, inProgress)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.ProgressEnabled, true)
            .Add(c => c.Href, "/movies/1"));

        cut.FindAll(".media-card-overlay-progress").Should().ContainSingle();
        cut.FindAll(".media-card-badges-progress").Should().BeEmpty();
    }

    private static IRenderedComponent<MediaCard> RenderSkeleton(BunitContext ctx, MediaCardStyleDto? style) =>
        ctx.Render<MediaCard>(p =>
        {
            p.Add(c => c.Skeleton, true).Add(c => c.FooterVisible, true);
            if (style is not null)
                p.AddCascadingValue(new MediaCardStyleContext(new MediaCardPreferencesDto { Default = style }));
        });

    [Test]
    public void Skeleton_ShouldKeepTitleAndSubtitleLines_ByDefault()
    {
        using var ctx = CreateContext();

        var cut = RenderSkeleton(ctx, null);

        cut.FindAll(".media-card-footer-skeleton .k7-skeleton").Should().HaveCount(2);
        cut.Find(".media-card").ClassList.Where(c => c.StartsWith("media-card--hover-", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [Test]
    public void Skeleton_ShouldTakeTheShapeAndHoverEffectOfTheCardStyle()
    {
        using var ctx = CreateContext();

        var withDetails = RenderSkeleton(ctx, new MediaCardStyleDto
        {
            ShowSubtitle = false,
            Details = [CardDetailField.Year],
            Hover = CardHoverStyle.Zoom
        });
        withDetails.FindAll(".media-card-footer-skeleton .k7-skeleton").Should().HaveCount(2);
        withDetails.Find(".media-card").ClassList.Should().Contain("media-card--hover-zoom");

        var artworkOnly = RenderSkeleton(ctx, new MediaCardStyleDto { ShowTitle = false, ShowSubtitle = false });
        artworkOnly.FindAll(".media-card-footer").Should().BeEmpty();

        var badges = RenderSkeleton(ctx, new MediaCardStyleDto
        {
            Details = [CardDetailField.Year],
            DetailsPlacement = CardDetailPlacement.Overlay
        });
        badges.FindAll(".media-card-footer-skeleton .k7-skeleton").Should().HaveCount(2);
    }

    [Test]
    public void Render_ShouldHideTitleAndSubtitle_WhenTheStyleHidesThem()
    {
        using var ctx = CreateContext();

        var titleOnly = RenderStyled(ctx, new MediaCardStyleDto { ShowSubtitle = false });
        titleOnly.FindAll(".media-card-title").Should().ContainSingle();
        titleOnly.FindAll(".media-card-subtitle").Should().BeEmpty();

        var bare = RenderStyled(ctx, new MediaCardStyleDto { ShowTitle = false, ShowSubtitle = false });
        bare.FindAll(".media-card-footer").Should().BeEmpty();
    }

    [TestCase(CardHoverStyle.Outline, null)]
    [TestCase(CardHoverStyle.Zoom, "media-card--hover-zoom")]
    [TestCase(CardHoverStyle.Lift, "media-card--hover-lift")]
    public void Render_ShouldFlagTheHoverStyle(CardHoverStyle hover, string? expectedClass)
    {
        using var ctx = CreateContext();

        var cut = RenderStyled(ctx, new MediaCardStyleDto { Hover = hover });

        var classes = cut.Find(".media-card").ClassList;
        classes.Where(c => c.StartsWith("media-card--hover-", StringComparison.Ordinal))
            .Should().BeEquivalentTo(expectedClass is null ? [] : new[] { expectedClass });
    }

    [Test]
    public void Render_ShouldKeepTheDefaultCard_WhenThereIsNoStyle()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, _styledMovie)
            .Add(c => c.FooterVisible, true));

        cut.FindAll(".media-card-title").Should().ContainSingle();
        cut.FindAll(".media-card-subtitle").Should().ContainSingle();
        cut.FindAll(".media-card-details").Should().BeEmpty();
        cut.FindAll(".media-card-badges").Should().BeEmpty();
    }

    [Test]
    public void Rerender_ShouldApplyANewStyle_WhenTheCascadedContextChanges()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<CascadingValue<MediaCardStyleContext>>(p => p
            .Add(c => c.Value, new MediaCardStyleContext(new MediaCardPreferencesDto()))
            .AddChildContent<MediaCard>(card => card
                .Add(c => c.Model, _styledMovie)
                .Add(c => c.FooterVisible, true)));
        cut.FindAll(".media-card-subtitle").Should().ContainSingle();

        cut.Render(p => p.Add(c => c.Value, new MediaCardStyleContext(
            new MediaCardPreferencesDto { Default = { ShowSubtitle = false } })));

        cut.FindAll(".media-card-subtitle").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldEnableLongPress_WhenOverlayEnabled()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();

        // Act
        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.Href, "/movies/1"));

        // Assert
        cut.Find("[data-longpress='true']").Should().NotBeNull();
        cut.Find("[data-longpress-target]").Should().NotBeNull();
    }

    [Test]
    public async Task Render_ShouldShowPlayMenuItem_WhenOverlayEnabledAndMenuOpened()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/movies/1"));

        // Act
        var activator = cut.Find(".media-card-menu-trigger");
        await cut.InvokeAsync(() => activator.Click());

        // Assert
        cut.FindAll(".k7-menu-item").Should().ContainSingle(item => item.TextContent.Contains("Play"));
    }

    [Test]
    public async Task OnLinkClick_ShouldInvokeOnFocused_WhenNavigating()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();
        var focused = false;

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Href, "/movies/1")
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.OnFocused, EventCallback.Factory.Create(this, () => focused = true)));

        // Act
        await cut.Find(".media-card-link").ClickAsync(new MouseEventArgs());

        // Assert
        focused.Should().BeTrue();
    }

    [Test]
    public async Task OnActivateClick_ShouldInvokeOnActivated_WhenNoHref()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();
        var activated = false;

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.OnActivated, EventCallback.Factory.Create(this, () => activated = true)));

        // Act
        await cut.Find(".media-card-link").ClickAsync(new MouseEventArgs());

        // Assert
        activated.Should().BeTrue();
    }

    [Test]
    public async Task OnKeyUp_ShouldInvokeOnActivated_WhenShortEnterPress()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();
        var activated = false;

        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.OnActivated, EventCallback.Factory.Create(this, () => activated = true)));

        var link = cut.Find(".media-card-link");

        // Act
        await link.KeyDownAsync("Enter");
        await link.KeyUpAsync("Enter");

        // Assert
        activated.Should().BeTrue();
    }

    [Test]
    public async Task OnKeyUp_ShouldNotNavigate_WhenStrayKeyUpArrivesAfterKeyboardLongPressMenuCloses()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel();
        var contextMenu = ctx.Services.GetRequiredService<IMediaCardContextMenuService>();

        var cut = ctx.Render(BuildCardWithHost(model, overlayEnabled: true, href: "/movies/1"));

        var card = cut.FindComponent<MediaCard>();
        var link = cut.Find(".media-card-link");

        // Holding Enter for a long-press opens the context menu. The physical
        // keyup that ends this hold is swallowed by navigation.js and never
        // reaches OnKeyUp - simulated here by invoking the JS-triggered open
        // callback directly instead of the real 600ms timer.
        await link.KeyDownAsync("Enter");
        await cut.InvokeAsync(() => card.Instance.OpenContextMenuFromLongPressAsync());
        cut.Find(".k7-menu-dropdown--open").Should().NotBeNull();

        // Closing the menu (e.g. pressing outside of it) resets
        // the long-press state and restores focus to the media card link.
        var backdrop = cut.Find(".k7-backdrop");
        await cut.InvokeAsync(() => backdrop.Click());
        contextMenu.Current.Should().BeNull();

        var navigationManager = ctx.Services.GetRequiredService<NavigationManager>();
        var uriBeforeStrayKeyUp = navigationManager.Uri;

        // Act - a stray keyup from the same Enter press lands back on the
        // media card link once focus is restored there.
        await link.KeyUpAsync("Enter");

        // Assert - it must not be misread as the release of a genuine short
        // press and triggers navigation.
        navigationManager.Uri.Should().Be(uriBeforeStrayKeyUp);
    }

    [Test]
    public void Render_ShouldShowOverlayProgress_WhenProgressEnabled()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel() with { Progress = 42, RuntimeMinutes = 120 };

        // Act
        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.ProgressEnabled, true)
            .Add(c => c.Href, "/movies/1"));

        // Assert
        cut.Find(".media-card-progress-bar").Should().NotBeNull();
        cut.Find(".media-card-overlay-progress").Should().NotBeNull();
        cut.Find(".media-card-overlay-progress-label").TextContent.Should().Contain("RemainingHoursMinutes");
    }

    [Test]
    public void Render_ShouldShowProgressPercent_WhenRuntimeUnknown()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel() with { Progress = 42 };

        // Act
        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.ProgressEnabled, true)
            .Add(c => c.Href, "/movies/1"));

        // Assert
        cut.Find(".media-card-overlay-progress-label").TextContent.Should().Contain("ProgressPercent");
    }

    [Test]
    public void Render_ShouldShowWatchedBadge_WhenWatched()
    {
        // Arrange
        using var ctx = CreateContext();
        var model = CreateModel() with { Watched = true };

        // Act
        var cut = ctx.Render<MediaCard>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.OverlayEnabled, true)
            .Add(c => c.WatchedStatusEnabled, true)
            .Add(c => c.Href, "/movies/1"));

        // Assert
        cut.Find(".media-card-watched").Should().NotBeNull();
        cut.FindAll(".media-card-overlay-watched").Should().BeEmpty();
    }

    private static RenderFragment BuildCardWithHost(
        MediaCardViewModel model,
        bool overlayEnabled,
        string href) => builder =>
    {
        builder.OpenComponent<MediaCardContextMenuHost>(0);
        builder.CloseComponent();

        builder.OpenComponent<MediaCard>(1);
        builder.AddAttribute(2, nameof(MediaCard.Model), model);
        builder.AddAttribute(3, nameof(MediaCard.OverlayEnabled), overlayEnabled);
        builder.AddAttribute(4, nameof(MediaCard.Href), href);
        builder.CloseComponent();
    };

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());

        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.Services.AddSingleton(Substitute.For<ICollectionService>());
        ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        var featureAccess = Substitute.For<IFeatureAccessService>();
        featureAccess.GetRoleAsync().Returns((string?)null);
        featureAccess.HasCapabilityAsync(Capability.CanRate).Returns(false);
        featureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist).Returns(false);
        ctx.Services.AddSingleton(featureAccess);
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(Substitute.For<ISyncPlayMediaLoader>());
        ctx.Services.AddSingleton(Substitute.For<IAudioPlayerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(new MediaCacheStore());

        // The card menu carries the Share entry: these tests run without the right to share.
        var sharingAccess = Substitute.For<IMediaSharingAccess>();
        sharingAccess.GetAsync(Arg.Any<CancellationToken>())
            .Returns(new K7.Shared.Dtos.Shares.MediaSharingAvailabilityDto());
        ctx.Services.AddSingleton(sharingAccess);
        var shareLocalizer = Substitute.For<IStringLocalizer<ShareMenuAction>>();
        shareLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(shareLocalizer);

        // The menu also carries "Report a problem": these tests run without the right to report.
        ctx.Services.AddSingleton(Substitute.For<IMediaIssueAccess>());
        var reportLocalizer = Substitute.For<IStringLocalizer<MediaMoreMenu>>();
        reportLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(reportLocalizer);
        ctx.Services.AddSingleton<MediaCardContextMenuService>();
        ctx.Services.AddSingleton<IMediaCardContextMenuService>(sp => sp.GetRequiredService<MediaCardContextMenuService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var contextMenuLocalizer = Substitute.For<IStringLocalizer<MediaCardContextMenu>>();
        contextMenuLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(contextMenuLocalizer);

        var mediaCardLocalizer = Substitute.For<IStringLocalizer<MediaCard>>();
        mediaCardLocalizer[Arg.Any<string>()].Returns(call =>
        {
            var key = call.Arg<string>();
            var value = key == "SeasonNumber" ? "Season {0}" : key;
            return new LocalizedString(key, value);
        });
        mediaCardLocalizer[Arg.Any<string>(), Arg.Any<object[]>()].Returns(call =>
        {
            var name = call.ArgAt<string>(0);
            var args = call.ArgAt<object[]>(1);
            return new LocalizedString(name, string.Format(name, args));
        });
        ctx.Services.AddSingleton(mediaCardLocalizer);

        var sharedLocalizer = Substitute.For<IStringLocalizer<SharedResource>>();
        sharedLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(sharedLocalizer);

        var reviewLocalizer = Substitute.For<IStringLocalizer<MediaReviewDialog>>();
        reviewLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(reviewLocalizer);

        return ctx;
    }

    private static MediaCardViewModel CreateModel() => new()
    {
        Id = Guid.NewGuid().ToString(),
        Kind = MediaCardKind.Poster,
        MediaType = MediaType.Movie,
        Title = "Test Movie"
    };
}
