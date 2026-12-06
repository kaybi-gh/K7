using System.Globalization;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Retrospectives;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class RetrospectiveViewTests
{
    private IMediaService _mediaService = null!;

    private BunitContext CreateContext(DeviceType deviceType = DeviceType.Desktop)
    {
        var ctx = new BunitContext();
        _mediaService = Substitute.For<IMediaService>();
        var deviceService = Substitute.For<IDeviceService>();
        deviceService.GetDeviceTypeAsync().Returns(deviceType);
        ctx.Services.AddSingleton(deviceService);
        ctx.Services.AddSingleton(Substitute.For<IAudioPlayerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(_mediaService);
        ctx.Services.AddSingleton(Substitute.For<IStreamUriService>());

        // Every resource reads as its own key: a sentence told in the third person is the
        // key with "Other" at the end.
        var localizer = Substitute.For<IStringLocalizer<RetrospectiveView>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        return ctx;
    }

    private static RetrospectiveItemDto Item(string name, int plays, string? subtitle = null, Guid? id = null) =>
        new() { Id = id, Name = name, Subtitle = subtitle, PlayCount = plays };

    private static RetrospectiveDto WithArtworks(int count)
    {
        var dto = MusicOnly();
        return dto with
        {
            Music = dto.Music! with
            {
                TopAlbums = Enumerable.Range(0, count)
                    .Select(i => Item($"Album {i}", 10 - i) with { ImageUrl = $"https://example.test/{i}.jpg" })
                    .ToList()
            }
        };
    }

    private static RetrospectiveDto MusicOnly(Guid? topTrackId = null) => new()
    {
        From = new DateOnly(2025, 1, 1),
        To = new DateOnly(2025, 12, 31),
        Year = 2025,
        TotalHours = 12,
        TotalPlays = 40,
        UniqueItems = 8,
        ActiveDays = 5,
        PlaysByHour = Enumerable.Repeat(1, 24).ToList(),
        PlaysByDayOfWeek = Enumerable.Repeat(2, 7).ToList(),
        Music = new RetrospectiveMusicDto
        {
            Hours = 12,
            Plays = 40,
            UniqueTracks = 8,
            UniqueArtists = 3,
            TopTracks = [Item("Favorite", 10, "Band", topTrackId), Item("Second", 6, "Band"), Item("Third", 5, "Band")],
            TopArtists = [Item("Band", 15)]
        }
    };

    private static void GoTo(IRenderedComponent<RetrospectiveView> cut, int index) =>
        cut.FindAll(".k7-story__segment")[index].Click();

    [Test]
    public void Render_ShouldShowAnEmptyState_WhenNothingWasPlayed()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, new RetrospectiveDto()));

        cut.Markup.Should().Contain("EmptyTitle");
        cut.FindAll(".k7-story").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldOnlyOfferTheSlidesWithSomethingToTell()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly()));

        // Intro, rhythm, tracks, artists, closing: no profile, no months, no genres, no video.
        cut.FindAll(".k7-story__segment").Should().HaveCount(5);
        cut.Find(".k7-story__label").TextContent.Should().Be("StoryTitle");
        cut.Find(".k7-story__name").TextContent.Should().Be("TocIntro");
        cut.Find(".retro__kicker").TextContent.Should().Be("KickerYear");
    }

    [Test]
    public void Backdrop_ShouldBeAMosaic_OnTheSlidesAboutTheWholePeriod()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, WithArtworks(6)));

        var tiles = cut.FindAll(".retro-mosaic__tile").Select(tile => tile.GetAttribute("src")).ToList();
        tiles.Should().HaveCount(24);
        tiles.Distinct().Should().HaveCount(6);
        // The first six columns never show an artwork twice in a row.
        tiles.Take(6).Should().NotEqual(tiles.Skip(6).Take(6));

        GoTo(cut, 2);
        cut.FindAll(".retro-mosaic").Should().BeEmpty();

        GoTo(cut, 4);
        cut.FindAll(".retro-mosaic").Should().ContainSingle();
    }

    [Test]
    public void Backdrop_ShouldKeepASingleArtwork_WhenTooFewAreKnown()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, WithArtworks(5)));

        cut.FindAll(".retro-mosaic").Should().BeEmpty();
    }

    private static RetrospectiveFactDto Fact(RetrospectiveFactKind kind, string name, double value = 3, double other = 0) =>
        new() { Kind = kind, Item = Item(name, 1), Value = value, OtherValue = other, Date = new DateOnly(2025, 3, 1) };

    [Test]
    public void Facts_ShouldTellTheFirstFour_OncePerTitle()
    {
        using var ctx = CreateContext();
        var dto = MusicOnly() with
        {
            Facts =
            [
                Fact(RetrospectiveFactKind.OnlyOne, "Band"),
                Fact(RetrospectiveFactKind.NewFavorite, "Band"),
                Fact(RetrospectiveFactKind.SerieCompleted, "Serie"),
                Fact(RetrospectiveFactKind.WeeklyRitual, "Other band", value: 6, other: 8),
                Fact(RetrospectiveFactKind.Rewatch, "Movie"),
                Fact(RetrospectiveFactKind.Bookends, "First song")
            ]
        };

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, dto));

        // Intro, rhythm, tracks, artists, facts, closing.
        cut.FindAll(".k7-story__segment").Should().HaveCount(6);
        GoTo(cut, 4);

        cut.Find(".retro__headline").TextContent.Should().Be("FactsHeadline");
        cut.FindAll(".retro-moment__text").Select(e => e.TextContent)
            .Should().Equal("Fact_OnlyOne", "Fact_SerieCompleted", "Fact_WeeklyRitual", "Fact_Rewatch");
    }

    [Test]
    public void Facts_ShouldHaveNoSlide_WhenASingleOneIsKnown()
    {
        using var ctx = CreateContext();
        var dto = MusicOnly() with { Facts = [Fact(RetrospectiveFactKind.Bookends, "First song")] };

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, dto));

        cut.FindAll(".k7-story__segment").Should().HaveCount(5);
    }

    [Test]
    public void Reviews_ShouldListTheBestAndTheWorstRatedTitles()
    {
        using var ctx = CreateContext();
        var dto = MusicOnly() with
        {
            Reviews = new RetrospectiveReviewsDto
            {
                Ratings = 12,
                Reviews = 0,
                AverageStars = 3.5,
                Highest = new RetrospectiveRatedGroupDto { Stars = 5, Count = 7, Items = [Item("Loved", 0), Item("Adored", 0)] },
                Lowest = new RetrospectiveRatedGroupDto { Stars = 0.5, Count = 1, Items = [Item("Hated", 0)] }
            }
        };

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, dto));
        GoTo(cut, 4);

        cut.Find(".retro__headline").TextContent.Should().Be("ReviewsHeadlineRatings");
        cut.FindAll(".retro-rank__name").Select(e => e.TextContent).Should().Equal("Loved", "Adored", "Hated");
        cut.FindAll(".retro-list .retro__note").Should().ContainSingle().Which.TextContent.Should().Be("RatedMore");
    }

    [Test]
    public void Personality_ShouldAddTheDistinctionsEarnedByRatingAndReviewing()
    {
        using var ctx = CreateContext();
        var dto = MusicOnly() with
        {
            Personality = RetrospectivePersonality.NightOwl,
            Reviews = new RetrospectiveReviewsDto { Ratings = 40, Reviews = 12, AverageStars = 2 },
            Distinctions = [RetrospectiveDistinction.Critic, RetrospectiveDistinction.ToughJudge, RetrospectiveDistinction.Rater]
        };

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, dto));
        GoTo(cut, 1);

        cut.FindAll(".retro__distinction").Select(e => e.TextContent.Trim())
            .Should().Equal("DistinctionLine", "DistinctionLineNext");
    }

    [Test]
    public void Toolbar_ShouldShowTheControlsOfThePage()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly())
            .Add(v => v.ToolbarContent, "<span class=\"year\">2025</span>"));

        cut.Find(".k7-story__tools .year").TextContent.Should().Be("2025");
    }

    [Test]
    public void Contents_ShouldNameEverySlide_AndJumpToTheOnePicked()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly()));

        cut.Find(".k7-story__contents-toggle").Click();

        var items = cut.FindAll(".k7-story__contents-item");
        items.Select(item => item.TextContent.Trim()[1..].Trim())
            .Should().Equal("TocIntro", "TocRhythm", "TocTracks", "TocArtists", "TocClosing");

        items[2].Click();

        cut.FindAll(".k7-story__contents").Should().BeEmpty();
        cut.Find(".retro__headline").TextContent.Should().Be("TracksHeadline");
    }

    [Test]
    public void Tracks_ShouldFeatureTheFirstOne_AndRankTheOthersFromTwo()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly()));

        GoTo(cut, 2);

        cut.Find(".retro-feature__name").TextContent.Should().Be("Favorite");
        cut.FindAll(".retro-rank__name").Select(e => e.TextContent).Should().Equal("Second", "Third");
        cut.FindAll(".retro-rank__number").Select(e => e.TextContent).Should().Equal("2", "3");
    }

    [Test]
    public void Render_ShouldSpeakOfTheOwner_WhenTheRetrospectiveIsSomeoneElses()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly() with { OwnerDisplayName = "Ada" }));

        cut.Find(".retro__kicker").TextContent.Should().Be("KickerYearOther");
        cut.Find(".retro__headline").TextContent.Should().Be("IntroHeadlineOther");
    }

    [Test]
    public void Render_ShouldDropTheVowelBeforeTheOwnersName_InFrench()
    {
        var culture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
        try
        {
            using var ctx = CreateContext();
            var localizer = ctx.Services.GetRequiredService<IStringLocalizer<RetrospectiveView>>();
            localizer["KickerYearOther"].Returns(new LocalizedString("KickerYearOther", "L'annee {1} de {0}"));

            var ada = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly() with { OwnerDisplayName = "Ada" }));
            var bob = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly() with { OwnerDisplayName = "Bob" }));

            ada.Find(".retro__kicker").TextContent.Should().Be("L'annee 2025 d'Ada");
            bob.Find(".retro__kicker").TextContent.Should().Be("L'annee 2025 de Bob");
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [Test]
    public void Sound_ShouldNotBeOffered_WithoutAllowSoundOrWithoutATrackToPlay()
    {
        using var ctx = CreateContext();

        var shared = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly(Guid.NewGuid())));
        var redacted = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly())
            .Add(v => v.AllowSound, true));

        shared.FindAll("[aria-pressed]").Should().BeEmpty();
        redacted.FindAll("[aria-pressed]").Should().BeEmpty();
    }

    [Test]
    public void Sound_ShouldStayOff_UntilAsked()
    {
        using var ctx = CreateContext();
        var trackId = Guid.NewGuid();

        var cut = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly(trackId))
            .Add(v => v.AllowSound, true));

        cut.Find("[aria-pressed]").GetAttribute("aria-pressed").Should().Be("false");
        cut.FindAll("audio").Should().BeEmpty();
        _mediaService.DidNotReceiveWithAnyArgs().GetMediaAsync(default);

        cut.Find("[aria-pressed]").Click();

        cut.Find("[aria-pressed]").GetAttribute("aria-pressed").Should().Be("true");
        _mediaService.Received(1).GetMediaAsync(trackId, Arg.Any<CancellationToken>(), Arg.Any<bool>());
        // The track could not be resolved here: the view stays silent instead of failing.
        cut.FindAll("audio").Should().BeEmpty();
    }

    [Test]
    public void Volume_ShouldShowItsSliderOnHover_AndTurnTheSoundOnWhenMoved()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly(Guid.NewGuid()))
            .Add(v => v.AllowSound, true));

        cut.FindAll(".retro-volume input[type=range]").Should().BeEmpty();

        cut.Find(".retro-volume").MouseOver();
        cut.Find(".retro-volume input[type=range]").Input("0.4");

        cut.Find("[aria-pressed]").GetAttribute("aria-pressed").Should().Be("true");

        cut.Find(".retro-volume input[type=range]").Input("0");

        cut.Find("[aria-pressed]").GetAttribute("aria-pressed").Should().Be("false");
    }

    [Test]
    public void Volume_ShouldStayAPlainSwitch_OffTheDesktop()
    {
        using var ctx = CreateContext(DeviceType.TV);
        var cut = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly(Guid.NewGuid()))
            .Add(v => v.AllowSound, true));

        cut.Find(".retro-volume").MouseOver();

        cut.FindAll(".retro-volume input[type=range]").Should().BeEmpty();
        cut.Find("[aria-pressed]").GetAttribute("aria-pressed").Should().Be("false");
    }

    [Test]
    public void Share_ShouldOnlyBeOffered_WhenTheParentHandlesIt()
    {
        using var ctx = CreateContext();
        var shared = 0;

        var without = ctx.Render<RetrospectiveView>(p => p.Add(v => v.Retrospective, MusicOnly()));
        var with = ctx.Render<RetrospectiveView>(p => p
            .Add(v => v.Retrospective, MusicOnly())
            .Add(v => v.OnShare, () => shared++));

        without.FindAll("[aria-label='Share']").Should().BeEmpty();
        with.Find("[aria-label='Share']").Click();
        shared.Should().Be(1);
    }
}

[TestFixture]
public class K7StoryTests
{
    private static RenderFragment<int> Slides => index => builder => builder.AddContent(0, $"slide {index}");

    [Test]
    public void Next_ShouldMoveToTheFollowingSlide_AndStopAtTheLastOne()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var index = 0;

        var cut = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 2)
            .Add(s => s.SlideContent, Slides)
            .Add(s => s.IndexChanged, (int value) => index = value));

        cut.Find(".k7-story__arrow--previous").HasAttribute("disabled").Should().BeTrue();

        cut.Find(".k7-story__arrow--next").Click();

        index.Should().Be(1);
        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 1");
        cut.FindAll(".k7-story__segment--done").Should().HaveCount(2);
        cut.Find(".k7-story__arrow--next").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void ArrowKeys_ShouldBeLeftToTheFocus_SoThatEveryControlCanBeReached()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 3)
            .Add(s => s.SlideContent, Slides));

        cut.Find(".k7-story").KeyDown("ArrowRight");
        cut.Find(".k7-story").KeyDown("End");

        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 0");
        cut.Find(".k7-story").HasAttribute("tabindex").Should().BeFalse();
    }

    [Test]
    public void Swipe_ShouldMoveThroughTheSlides_WhenTheFingerGoesSideways()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 3)
            .Add(s => s.SlideContent, Slides));

        Swipe(cut, fromX: 300, fromY: 200, toX: 100, toY: 220);
        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 1");

        Swipe(cut, fromX: 100, fromY: 200, toX: 300, toY: 180);
        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 0");
    }

    [Test]
    public void Swipe_ShouldLeaveTheSlide_WhenTheFingerScrollsOrBarelyMoves()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 3)
            .Add(s => s.SlideContent, Slides));

        Swipe(cut, fromX: 300, fromY: 400, toX: 220, toY: 100);
        Swipe(cut, fromX: 300, fromY: 200, toX: 280, toY: 200);

        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 0");
    }

    private static void Swipe(IRenderedComponent<K7Story> cut, double fromX, double fromY, double toX, double toY)
    {
        cut.Find(".k7-story__slide").TouchStart(new TouchEventArgs
        {
            Touches = [new TouchPoint { ClientX = fromX, ClientY = fromY }]
        });
        cut.Find(".k7-story__slide").TouchEnd(new TouchEventArgs
        {
            ChangedTouches = [new TouchPoint { ClientX = toX, ClientY = toY }]
        });
    }

    [Test]
    public void Label_ShouldNameTheStoryBeforeThePosition()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var unnamed = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 2)
            .Add(s => s.SlideContent, Slides));
        var named = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 2)
            .Add(s => s.SlideContent, Slides)
            .Add(s => s.Label, "My story"));

        unnamed.FindAll(".k7-story__label").Should().BeEmpty();
        named.Find(".k7-story__position").TextContent.Should().StartWith("My story");
    }

    [Test]
    public void Segment_ShouldJumpToItsSlide()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 4)
            .Add(s => s.SlideContent, Slides));

        cut.FindAll(".k7-story__segment")[3].Click();

        cut.Find(".k7-story__slide").TextContent.Should().Contain("slide 3");
        cut.FindAll(".k7-story__segment")[3].GetAttribute("aria-current").Should().Be("step");
    }

    [Test]
    public void Contents_ShouldOnlyBeOffered_WhenTheSlidesAreNamed()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var unnamed = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 2)
            .Add(s => s.SlideContent, Slides));
        var named = ctx.Render<K7Story>(p => p
            .Add(s => s.Count, 2)
            .Add(s => s.SlideContent, Slides)
            .Add(s => s.Titles, ["First", "Second"]));

        unnamed.FindAll(".k7-story__contents-toggle").Should().BeEmpty();
        named.Find(".k7-story__name").TextContent.Should().Be("First");

        named.Find(".k7-story__contents-toggle").Click();
        named.FindAll(".k7-story__slide").Should().BeEmpty();

        named.Find(".k7-story").KeyDown("Escape");
        named.Find(".k7-story__slide").TextContent.Should().Contain("slide 0");
    }
}
