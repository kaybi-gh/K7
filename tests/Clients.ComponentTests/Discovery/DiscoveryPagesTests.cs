using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class DiscoveryPagesTests
{
    private IDiscoveryService _service = null!;
    private IK7Snackbar _snackbar = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _snackbar = Substitute.For<IK7Snackbar>();
    }

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service, _snackbar);

    private static ExternalTitleDetailsDto Details(
        bool canRequest = true,
        bool inWatchlist = false,
        MediaRequestDto? request = null,
        Guid? catalogMediaId = null,
        int? quotaRemaining = null) =>
        new()
        {
            MediaType = MediaType.Movie,
            ExternalId = "603",
            Title = "The Matrix",
            ReleaseYear = 1999,
            Overview = "A hacker learns the truth.",
            Genres = ["Action", "Science Fiction"],
            RuntimeMinutes = 136,
            CanRequest = canRequest,
            InWatchlist = inWatchlist,
            Request = request,
            RequestStatus = request?.Status,
            CatalogMediaId = catalogMediaId,
            QuotaRemaining = quotaRemaining
        };

    private void SetTitle(ExternalTitleDetailsDto? details) =>
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(details);

    private IRenderedComponent<ExternalTitlePage> RenderTitlePage(BunitContext ctx, string kind = "movies") =>
        ctx.Render<ExternalTitlePage>(parameters => parameters
            .Add(page => page.Kind, kind)
            .Add(page => page.ExternalId, "603"));

    [Test]
    public void Discover_ShouldSayThePageIsOff_AndAskForNoRows_WhenItIsDisabled()
    {
        _service = DiscoveryTestSetup.CreateService(discover: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DisabledTitle"));
        _service.DidNotReceive().GetDiscoveryRowsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldTitleEachRowWithItsReason()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.BecauseYouWatched,
                Subject = "Dune",
                Items = [DiscoveryTestSetup.Title("1", "Arrival"), DiscoveryTestSetup.Title("2", "Blade Runner 2049")]
            },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.MoreFromPerson, Subject = "Denis Villeneuve", Items = [DiscoveryTestSetup.Title("3", "Sicario")] },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouLike, Subject = "Drama", Items = [DiscoveryTestSetup.Title("4", "Aftersun")] },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trakt, Items = [DiscoveryTestSetup.Title("6", "Past Lives")] }
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal(
            "RowBecauseYouWatched(Dune)",
            "RowMoreFromPerson(Denis Villeneuve)",
            "RowBecauseYouLike(Drama)",
            "RowTrending",
            "RowTrakt"));
        cut.FindAll("a.stub-card").Select(a => a.TextContent).Should().Contain(["Arrival", "Blade Runner 2049", "Flow"]);
        cut.Find("a.stub-card").GetAttribute("href").Should().Be("/discover/movies/1");
    }

    [Test]
    public void Discover_ShouldShowAnEmptyState_WhenThereIsNothingToSuggest()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
    }

    [Test]
    public void Discover_ShouldLeadToTheBrowseView_FromTheRowsItCanListInFull()
    {
        ExternalTitleDto[] titles = [.. Enumerable.Range(1, 3).Select(i => DiscoveryTestSetup.Title($"{i}", $"Movie {i}"))];
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouWatched, Subject = "Dune", Items = titles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.BecauseYouLike, Subject = "Science Fiction", Items = titles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = titles },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Upcoming, Items = titles }
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel").Count.Should().Be(4));
        cut.FindAll(".stub-carousel h2")[^1].TextContent.Should().Be("RowUpcoming");

        // A row about one title has no list to open.
        cut.FindAll(".stub-carousel")
            .Select(row => row.QuerySelector(".stub-carousel-actions a")?.GetAttribute("href"))
            .Should().Equal(
                null,
                "/discover/browse?genreName=Science%20Fiction",
                "/discover/browse",
                "/discover/browse?period=upcoming");
    }

    [Test]
    public void Discover_ShouldOfferToBrowseEverything_FromItsOnlyBar_EvenWithNoSuggestion()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find(".discover-page__actions a").GetAttribute("href").Should().Be("/discover/browse"));
        cut.FindAll(".discover-page__actions input").Should().ContainSingle();
        cut.FindAll("h1, h2").Should().ContainSingle();
    }

    [Test]
    public void Discover_ShouldBrowseTheChosenKind()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions [role=radio]").Should().HaveCount(4));

        cut.FindAll(".discover-page__actions [role=radio]").Single(tab => tab.TextContent.Trim() == "TabSeries").Click();

        cut.Find(".discover-page__actions a").GetAttribute("href").Should().Be("/discover/browse?type=series");
    }

    [Test]
    public void Discover_ShouldStayUsable_WhenTheRowsCannotBeRead()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<DiscoveryRowDto>>(_ => throw new HttpRequestException());
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
    }

    [Test]
    public void TitlePage_ShouldSayNotFound_WhenTheServerDoesNotGiveTheTitle()
    {
        SetTitle(null);
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("NotFoundTitle"));
    }

    [Test]
    public void TitlePage_ShouldAskNothing_WhenTheAddressNamesAnotherKind()
    {
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx, kind: "album");

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("NotFoundTitle"));
        _service.DidNotReceive().GetExternalTitleAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void DiscoverPage_ShouldSayTheServerFailed_NotThatDiscoveryIsOff_AndReadAgainOnDemand()
    {
        var down = true;
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(_ => down
            ? throw new HttpRequestException("down")
            : Task.FromResult(new DiscoveryAvailabilityDto { DiscoverEnabled = true, MovieDiscoverEnabled = true }));
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("LoadFailedTitle"));
        cut.Markup.Should().NotContain("DisabledTitle");

        down = false;
        cut.Find("[data-testid='load-retry']").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().NotContain("LoadFailedTitle"));
        cut.Markup.Should().NotContain("DisabledTitle");
    }

    [Test]
    public void BrowsePage_ShouldSayTheServerFailed_NotThatDiscoveryIsOff()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='load-retry']").Should().NotBeNull());
        cut.Markup.Should().Contain("LoadFailedTitle").And.NotContain("DisabledTitle");
    }

    [Test]
    public void BrowsePage_ShouldNameEachOfItsLists_ForAScreenReader()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => cut.FindAll("button.k7-select").Select(list => list.GetAttribute("aria-label"))
            .Should().Equal("Genre", "Period", "Year", "Sort"));
    }

    [Test]
    public void WatchlistPage_ShouldSayTheServerFailed_NotThatTheWatchlistIsOff()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceWatchlistPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='load-retry']").Should().NotBeNull());
        cut.Markup.Should().Contain("LoadFailedTitle").And.NotContain("DisabledTitle");
    }

    [Test]
    public void TitlePage_ShouldSayTheServerFailed_AndReadAgainOnDemand()
    {
        var down = true;
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(_ => down ? throw new HttpRequestException("down") : Task.FromResult<ExternalTitleDetailsDto?>(Details()));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("LoadFailedTitle"));
        cut.Markup.Should().NotContain("NotFoundTitle", "a server that fails is not a title that does not exist");

        down = false;
        cut.Find("[data-testid='external-title-retry']").Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("The Matrix"));
    }

    [Test]
    public void TitlePage_ShouldKeepWhatItShows_WhenReadingItAgainFails()
    {
        var calls = 0;
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(_ => ++calls == 1 ? Task.FromResult<ExternalTitleDetailsDto?>(Details()) : throw new HttpRequestException("down"));
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending), null));
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-request']").Should().NotBeNull());

        cut.Find("[data-testid='external-title-request']").Click();

        cut.WaitForAssertion(() => calls.Should().BeGreaterThan(1));
        cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("The Matrix");
        cut.Markup.Should().NotContain("LoadFailedTitle").And.NotContain("NotFoundTitle");
    }

    [Test]
    public void TitlePage_ShouldShowTheTitleWithoutTheWatchlist_WhenTheServerCannotSayWhatIsOn()
    {
        SetTitle(Details());
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("The Matrix"));
        cut.Markup.Should().NotContain("AddToWatchlist");
    }

    [Test]
    public void TitlePage_ShouldOpenTheWholeOverview_WhenItIsClicked()
    {
        SetTitle(Details());
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-overview']").Should().NotBeNull());

        cut.Find("[data-testid='media-hero-overview']").Click();

        ctx.Services.GetRequiredService<IK7DialogService>().Received(1).ShowAsync<OverviewDialog>(
            "The Matrix", Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void TitlePage_ShouldDescribeTheTitle_AndOfferToRequestAndKeepIt()
    {
        SetTitle(Details(quotaRemaining: 2));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("The Matrix"));
        cut.Markup.Should().Contain("A hacker learns the truth.").And.Contain("Runtime(2,16)").And.Contain("1999");
        cut.Markup.Should().Contain("Request").And.Contain("AddToWatchlist").And.Contain("QuotaRemaining(2)");
    }

    [Test]
    public void TitlePage_ShouldNotOfferToRequest_WhenTheAccountMayNot()
    {
        SetTitle(Details(canRequest: false));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWatchlist"));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain("Request");
    }

    [Test]
    public void TitlePage_ShouldNotOfferTheWatchlist_WhenItIsTurnedOff()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false);
        SetTitle(Details());
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));
        cut.Markup.Should().NotContain("AddToWatchlist");
    }

    [Test]
    public void TitlePage_ShouldSendTheRequest_AndReadTheTitleAgain()
    {
        SetTitle(Details());
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending), null));
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "Request").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(2).GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldExplainARefusal_WhenTheQuotaIsReached()
    {
        SetTitle(Details());
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(null, MediaRequestErrorCodes.QuotaExceeded));
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "Request").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("ErrorQuotaExceeded", K7Severity.Warning, Arg.Any<string?>()));
    }

    [Test]
    public void TitlePage_ShouldAddToTheWatchlist_ThenOfferToRemove()
    {
        SetTitle(Details());
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWatchlist"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "AddToWatchlist").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("RemoveFromWatchlist"));
        _service.Received(1).AddToWatchlistAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldRemoveFromTheWatchlist_WhenTheTitleIsInIt()
    {
        SetTitle(Details(inWatchlist: true));
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("RemoveFromWatchlist"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "RemoveFromWatchlist").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWatchlist"));
        _service.Received(1).RemoveFromWatchlistAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldShowHowFarTheDownloadIs_WhenTheRequestIsApproved()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Approved, new MediaRequestProgressDto
        {
            State = MediaRequestProgressStates.Downloading,
            Percent = 64
        });
        SetTitle(Details(canRequest: false, request: request));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DownloadingPercent(64)"));
        cut.Markup.Should().Contain("StatusApproved").And.Contain("RequestedBy(Camille)");
    }

    [Test]
    public void TitlePage_ShouldGiveTheReason_WhenTheRequestWasDeclined()
    {
        SetTitle(Details(request: DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Declined, declineReason: "Too big")));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DeclinedReason(Too big)"));
    }

    [Test]
    public void TitlePage_ShouldLeadToTheCatalog_WhenTheServerNowHasTheTitle()
    {
        var mediaId = Guid.NewGuid();
        SetTitle(Details(canRequest: false, catalogMediaId: mediaId));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find($"a[href='/movies/{mediaId}']").TextContent.Should().Contain("OpenInCatalog"));
        cut.Markup.Should().NotContain("AddToWatchlist");
    }

    [Test]
    public void TitlePage_ShouldOfferTheTrailer_WhenTheProviderHasOne()
    {
        SetTitle(Details() with
        {
            Trailers = [new TrailerDto { Key = "abc", Name = "Trailer", Site = "YouTube", Type = "Trailer" }]
        });
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "Trailer").Click();

        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();
        var links = ctx.Services.GetRequiredService<IExternalLinkService>();
        cut.WaitForAssertion(() => dialogs.ReceivedCalls().Concat(links.ReceivedCalls()).Should().NotBeEmpty());
    }

    [Test]
    public void TitlePage_ShouldNotOfferATrailer_WhenTheProviderHasNone()
    {
        SetTitle(Details());
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain("Trailer");
    }

    [Test]
    public void TitlePage_ShouldCreditThoseWhoMadeTheTitle_EachLeadingToTheirPage()
    {
        var catalogPersonId = Guid.NewGuid();
        SetTitle(Details() with
        {
            Credits =
            [
                new ExternalCreditDto { PersonExternalId = "9339", Name = "Lana Wachowski", Job = ExternalCreditJobs.Director },
                new ExternalCreditDto { PersonExternalId = "6384", Name = "Keanu Reeves", Character = "Neo", CatalogPersonId = catalogPersonId },
                new ExternalCreditDto { PersonExternalId = "2975", Name = "Laurence Fishburne", Character = "Morpheus" }
            ]
        });
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='external-title-credits'] .personrole-item").Should().HaveCount(3));
        var cards = cut.FindAll("[data-testid='external-title-credits'] .personrole-item");
        cards.Select(card => card.QuerySelector(".person-title")!.TextContent)
            .Should().Equal("Lana Wachowski", "Keanu Reeves", "Laurence Fishburne");
        cards.Select(card => card.QuerySelector(".person-subtitle")!.TextContent)
            .Should().Equal("JobDirector", "Neo", "Morpheus");

        // The server has the second one: their card opens the page of the catalog.
        cards.Select(card => card.GetAttribute("href"))
            .Should().Equal("/discover/persons/9339", $"/persons/{catalogPersonId}", "/discover/persons/2975");

        // The credits are under the hero: the page scrolls to them like the page of a movie.
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeTrue();
        cut.Find("[data-tv-scroll-zone='below'] [data-testid='external-title-credits']").Should().NotBeNull();
    }

    [Test]
    public void TitlePage_ShouldShowNoCredits_WhenTheProviderGivesNone()
    {
        SetTitle(Details());
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));
        cut.FindAll("[data-testid='external-title-credits']").Should().BeEmpty();
    }

    [Test]
    public void Discover_ShouldOfferTheWatchlistInTheMenuOfACard()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Flow"));

        cut.ClickMenuItem("AddToWatchlist");

        cut.WaitForAssertion(() => cut.MenuItems().Should().Contain("RemoveFromWatchlist"));
        _service.Received(1).AddToWatchlistAsync(MediaType.Movie, "5", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldKeepOnlyOneKindOfTitle_WhenAKindIsChosen()
    {
        ExternalTitleDto[] movies = [.. Enumerable.Range(1, 3).Select(i => DiscoveryTestSetup.Title($"1{i}", $"Movie {i}"))];
        ExternalTitleDto[] series =
        [
            .. Enumerable.Range(1, 3).Select(i => DiscoveryTestSetup.Title($"2{i}", $"Show {i}") with { MediaType = MediaType.Serie })
        ];
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [.. movies, .. series] },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trakt, Items = [.. movies.Take(2), .. series] }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel").Count.Should().Be(2));

        cut.FindAll(".discover-page__actions [role=radio]").Single(tab => tab.TextContent.Trim() == "TabMovies").Click();

        // The second row has two movies only: too short to stay.
        cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("RowTrending");
        cut.FindAll("a.stub-card").Select(a => a.TextContent).Should().Equal("Movie 1", "Movie 2", "Movie 3");

        cut.FindAll(".discover-page__actions [role=radio]").Single(tab => tab.TextContent.Trim() == "TabSeries").Click();

        cut.FindAll(".stub-carousel").Count.Should().Be(2);
        cut.Markup.Should().NotContain("Movie 1");
    }

    [Test]
    public void Discover_ShouldSayACategoryIsEmpty_WhenAKindLeavesNothing()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Flow"));

        cut.FindAll(".discover-page__actions [role=radio]").Single(tab => tab.TextContent.Trim() == "TabSeries").Click();

        cut.Markup.Should().Contain("EmptyFilterTitle");
        cut.Markup.Should().NotContain("Flow");
    }

    [Test]
    public void Discover_ShouldNotOfferTheWatchlistInTheMenu_WhenItIsTurnedOff()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false);
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] }
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.MenuItems().Should().Equal("Open"));
    }

    private static IReadOnlyList<string> Cards(IRenderedComponent<MySpaceWatchlistPage> cut) =>
        [.. cut.FindAll("a.stub-card").Select(card => card.TextContent)];

    private static void ShowRequests(IRenderedComponent<MySpaceWatchlistPage> cut) =>
        cut.FindAll(".k7-button-group button").First(b => b.TextContent.Trim() == "Requests").Click();

    [Test]
    public void Watchlist_ShouldShowTheTitlesFirst_AndTheRequestsInTheirOwnView()
    {
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WatchlistItemDto>)
        [
            DiscoveryTestSetup.WatchlistItem("1", "Arrival")
        ]);
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaRequestDto>)
        [
            DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending),
            DiscoveryTestSetup.Request("3", "Flow", MediaRequestStatus.Declined, declineReason: "Not this month")
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceWatchlistPage>();

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Arrival"));
        cut.Markup.Should().NotContain("InWatchlist", "every card of the list is in it");

        ShowRequests(cut);

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Sicario", "Flow"));
        cut.Markup.Should().Contain("StatusPending").And.Contain("StatusDeclined").And.Contain("Not this month");
    }

    [Test]
    public void Watchlist_ShouldLinkToDiscover_OnlyWhenTheAccountMayUseIt()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => cut.Find("a[href='/discover']").TextContent.Should().Contain("Discover"));

        _service = DiscoveryTestSetup.CreateService(discover: false);
        using var other = CreateContext();
        var off = other.Render<MySpaceWatchlistPage>();

        off.WaitForAssertion(() => off.Markup.Should().Contain("EmptyTitle"));
        off.FindAll("a[href='/discover']").Should().BeEmpty();
    }

    [Test]
    public void Watchlist_ShouldRemoveATitle_FromTheMenuOfItsCard()
    {
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WatchlistItemDto>)
        [
            DiscoveryTestSetup.WatchlistItem("9", "Severance", MediaType.Serie),
            DiscoveryTestSetup.WatchlistItem("1", "Arrival")
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(2));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).Where(text => text == "Remove")
            .Should().HaveCount(2, "the only way to remove a title is the menu of its card");

        cut.ClickMenuItem("Remove");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Arrival"));
        _service.Received(1).RemoveFromWatchlistAsync(MediaType.Serie, "9", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Watchlist_ShouldKeepTheTitle_WhenTheServerRefusesToRemoveIt()
    {
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WatchlistItemDto>)
        [
            DiscoveryTestSetup.WatchlistItem("1", "Arrival")
        ]);
        _service.RemoveFromWatchlistAsync(MediaType.Movie, "1", Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException()));
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Arrival"));

        cut.ClickMenuItem("Remove");

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("ActionFailed", K7Severity.Error, Arg.Any<string?>()));
        Cards(cut).Should().Equal("Arrival");
    }

    [Test]
    public void Watchlist_ShouldRemoveSeveralTitlesAtOnce()
    {
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WatchlistItemDto>)
        [
            DiscoveryTestSetup.WatchlistItem("1", "Arrival"),
            DiscoveryTestSetup.WatchlistItem("2", "Sicario"),
            DiscoveryTestSetup.WatchlistItem("3", "Flow")
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(3));

        // The menu of a card starts the selection with that card.
        cut.ClickMenuItem("Select");
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("SelectedCount(1)"));
        cut.FindAll("a.stub-card").Select(card => card.GetAttribute("href")).Should().AllSatisfy(
            href => href.Should().BeNullOrEmpty("a selected card no longer leads to its page"));
        cut.FindAll(".my-space-select-item")[2].Click();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("SelectedCount(2)"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "RemoveSelected").Click();

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Sicario"));
        _service.Received(1).RemoveFromWatchlistAsync(MediaType.Movie, "1", Arg.Any<CancellationToken>());
        _service.Received(1).RemoveFromWatchlistAsync(MediaType.Movie, "3", Arg.Any<CancellationToken>());
        _service.DidNotReceive().RemoveFromWatchlistAsync(MediaType.Movie, "2", Arg.Any<CancellationToken>());
        _snackbar.Received(1).Add("RemoveSelectedSuccess(2)", K7Severity.Success, Arg.Any<string?>());
        cut.Markup.Should().NotContain("SelectedCount");
    }

    [Test]
    public void Watchlist_ShouldSelectEveryTitle_ThenNone()
    {
        _service.GetMyWatchlistAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WatchlistItemDto>)
        [
            DiscoveryTestSetup.WatchlistItem("1", "Arrival"),
            DiscoveryTestSetup.WatchlistItem("2", "Sicario")
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(2));

        cut.Find("button[aria-label='Select']").Click();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "SelectAll").Click();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("SelectedCount(2)"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "DeselectAll").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("SelectedCount(0)"));
        cut.FindAll("button").First(b => b.TextContent.Trim() == "RemoveSelected").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Watchlist_ShouldStopFollowingAnArtist()
    {
        var followed = DiscoveryTestSetup.Request("a1", "Daft Punk", MediaRequestStatus.Available) with
        {
            MediaType = MediaType.MusicArtist,
            FollowNewReleases = true
        };
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaRequestDto>)
        [
            followed,
            DiscoveryTestSetup.Request("3", "Flow", MediaRequestStatus.Approved)
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
        ShowRequests(cut);
        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Daft Punk", "Flow"));

        cut.MenuItems(cardIndex: 1).Should().NotContain("Unfollow");
        cut.ClickMenuItem("Unfollow");

        cut.WaitForAssertion(() => _service.Received(1).UnfollowArtistAsync(followed.Id, Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Watchlist_ShouldCancelARequestThatIsStillPending()
    {
        var pending = DiscoveryTestSetup.Request("2", "Sicario", MediaRequestStatus.Pending);
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaRequestDto>)
        [
            pending,
            DiscoveryTestSetup.Request("3", "Flow", MediaRequestStatus.Approved)
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
        ShowRequests(cut);
        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Sicario", "Flow"));

        cut.MenuItems(cardIndex: 1).Should().NotContain("CancelRequest", "only a pending request can be cancelled by its author");
        cut.ClickMenuItem("CancelRequest");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Flow"));
        _service.Received(1).DeleteMediaRequestAsync(pending.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Watchlist_ShouldNotReadTheList_WhenOnlyRequestsAreOn()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceWatchlistPage>();

        cut.WaitForAssertion(() => _service.Received(1).GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()));
        _service.DidNotReceive().GetMyWatchlistAsync(Arg.Any<CancellationToken>());
        cut.Markup.Should().NotContain("EmptyTitle");
    }

    [Test]
    public void Watchlist_ShouldSayEverythingIsOff_WhenNothingIsEnabledAndNothingWasAsked()
    {
        _service = DiscoveryTestSetup.CreateService(watchlist: false, requests: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<MySpaceWatchlistPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DisabledTitle"));
    }

    [Test]
    public void Discover_ShouldOnlyOfferTheKindsOfTitleTheServerSuggests()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            MovieDiscoverEnabled = true,
            SerieDiscoverEnabled = true
        });
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.FindAll(".k7-button-group-item").Select(item => item.TextContent.Trim()).Should().Equal("TabAll", "TabMovies", "TabSeries");
        _service.DidNotReceive().GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldHaveNoSelector_WhenOneKindOfTitleIsSuggested()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            MusicDiscoverEnabled = true
        });
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.FindAll(".k7-button-group-item").Should().BeEmpty();
        _service.DidNotReceive().GetDiscoveryRowsAsync(Arg.Any<CancellationToken>());
        _service.Received(1).GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());
    }
}
