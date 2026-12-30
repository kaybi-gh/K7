using Bunit.TestDoubles;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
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
        _wishes = true;
    }

    private bool _wishes;

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service, _snackbar, _wishes);

    private static ICollectionService Collections(BunitContext ctx) => ctx.Services.GetRequiredService<ICollectionService>();

    private static ExternalTitleDetailsDto Details(
        bool canRequest = true,
        bool inWishes = false,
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
            InWishes = inWishes,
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
        _service.DidNotReceive().GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldTitleEachRowWithItsReason()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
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
        _service.GetDiscoveryPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryPreferencesDto { ShowSeeAll = true });
        ExternalTitleDto[] titles = [.. Enumerable.Range(1, 3).Select(i => DiscoveryTestSetup.Title($"{i}", $"Movie {i}"))];
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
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
            .Select(row => row.GetAttribute("data-see-all"))
            .Should().Equal(
                null,
                "/discover/browse?genreName=Science%20Fiction",
                "/discover/browse",
                "/discover/browse?period=upcoming");
    }

    [Test]
    public void Discover_ShouldKeepTheFullListsToItsBar_WhenTheLinksWereNotAskedFor()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
            [new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("1", "Flow")] }]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel h2").Should().ContainSingle());
        cut.Find(".stub-carousel").GetAttribute("data-see-all").Should().BeNull();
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

    private static void Choose(IRenderedComponent<DiscoverPage> cut, string tab) =>
        cut.FindAll(".discover-page__actions [role=radio]").Single(option => option.TextContent.Trim() == tab).Click();

    [Test]
    public void Discover_ShouldBrowseTheChosenKind()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions [role=radio]").Select(tab => tab.TextContent.Trim())
            .Should().Equal("Movies", "Series", "Music"));

        Choose(cut, "Series");

        cut.Find("[data-testid='discover-browse']").GetAttribute("href").Should().Be("/discover/browse?type=series");

        // The music tab browses the albums.
        Choose(cut, "Music");

        cut.Find("[data-testid='discover-browse']").GetAttribute("href").Should().StartWith("/discover/browse?type=");
        cut.Find("[data-testid='discover-browse']").GetAttribute("href").Should().NotBe("/discover/browse?type=series");
    }

    [Test]
    public void Discover_ShouldStayUsable_WhenTheRowsCannotBeRead()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>())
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
    public void TitlePage_ShouldShowTheTitle_WhenTheServerCannotSayWhatIsOn()
    {
        SetTitle(Details());
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("The Matrix"));
        cut.Markup.Should().Contain("AddToWishes", "wishes follow the right to keep collections, not the discovery settings");
    }

    [Test]
    public void TitlePage_ShouldSayDiscoverIsOff_AndReadNothing_WhenItsKindIsNotSuggested()
    {
        SetTitle(Details());
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = true
        });
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-disabled']").TextContent.Should().Contain("DisabledTitle"));
        _service.DidNotReceive().GetExternalTitleAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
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
        cut.Markup.Should().Contain("Request").And.Contain("AddToWishes").And.Contain("QuotaRemaining(2)");
        cut.Find("[data-testid='external-title-add-to-collection']").Should().NotBeNull();
    }

    [Test]
    public void TitlePage_ShouldNotOfferToRequest_WhenTheAccountMayNot()
    {
        SetTitle(Details(canRequest: false));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWishes"));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain("Request");
    }

    [Test]
    public void TitlePage_ShouldNotOfferTheWishes_WhenTheAccountMayNotKeepCollections()
    {
        _wishes = false;
        SetTitle(Details());
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("The Matrix"));
        cut.Markup.Should().NotContain("AddToWishes");
        cut.FindAll("[data-testid='external-title-add-to-collection']").Should().BeEmpty();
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
    public void TitlePage_ShouldAddToTheWishes_ThenOfferToRemove()
    {
        SetTitle(Details());
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWishes"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "AddToWishes").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("RemoveFromWishes"));
        Collections(ctx).Received(1).AddWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldRemoveFromTheWishes_WhenTheTitleIsInThem()
    {
        SetTitle(Details(inWishes: true));
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("RemoveFromWishes"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "RemoveFromWishes").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("AddToWishes"));
        Collections(ctx).Received(1).RemoveWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldOpenThePickerOfTheWishCollections()
    {
        SetTitle(Details());
        using var ctx = CreateContext();
        var cut = RenderTitlePage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-add-to-collection']").Should().NotBeNull());

        cut.Find("[data-testid='external-title-add-to-collection']").Click();

        ctx.Services.GetRequiredService<IK7DialogService>().Received(1).ShowAsync<AddToCollectionDialog>(
            "AddToCollection",
            Arg.Is<K7DialogParameters>(p => (string?)p["ExternalId"] == "603"),
            Arg.Any<K7DialogOptions>());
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
    public void TitlePage_ShouldShowTheTitleAsRequested_InsteadOfTheButton_WhenTheServiceAlreadyWatchesForIt()
    {
        SetTitle(Details(canRequest: false) with { InService = true, RequestStatus = MediaRequestStatus.Approved });
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-in-service']").TextContent.Should()
            .Contain("StatusApproved").And.Contain("InServiceHint"));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain("Request");
    }

    [Test]
    public void TitlePage_ShouldSayTheRequestIsTheirs_ToItsAuthor()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with { IsOwn = true };
        SetTitle(Details(canRequest: false, request: request));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-requested-by']").TextContent.Should().Be("RequestedByYou"));
    }

    [Test]
    public void TitlePage_ShouldOfferToJoin_AndSendTheVoice_WhenSomeoneElseWaitsForTheTitle()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with
        {
            RequestedByUserId = Guid.Empty,
            RequestedByName = null,
            RequesterCount = 2
        };
        SetTitle(Details(canRequest: false, request: request) with
        {
            JoinableRequests = [request],
            RequestAction = ExternalTitleRequestAction.Join,
            JoinableRequestId = request.Id
        });
        _service.JoinMediaRequestAsync(request.Id, Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(request with { IsOwn = true, RequesterCount = 3 }, null));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-requester-count']").TextContent.Should().Be("RequesterCount(2)"));
        cut.Find("[data-testid='external-title-join']").HasAttribute("disabled").Should().BeFalse();
        cut.Markup.Should().Contain("JoinHint");

        cut.Find("[data-testid='external-title-join']").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("JoinedPending", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(1).JoinMediaRequestAsync(request.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void TitlePage_ShouldDisableJoining_AndSayWhy_WhenTheQuotaIsReached()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with { RequestedByName = null };
        SetTitle(Details(canRequest: false, request: request) with
        {
            JoinableRequests = [request],
            RequestAction = ExternalTitleRequestAction.QuotaReached
        });
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-join']").HasAttribute("disabled").Should().BeTrue());
        cut.Markup.Should().Contain("JoinQuotaReached");
    }

    [Test]
    public void TitlePage_ShouldOfferNoJoin_WhenTheAccountAlreadyWaits()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with { IsOwn = true, RequesterCount = 2 };
        SetTitle(Details(canRequest: false, request: request));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-requested-by']").TextContent.Should().Be("RequestedByYou"));
        cut.FindAll("[data-testid='external-title-join']").Should().BeEmpty();
    }

    [Test]
    public void TitlePage_ShouldOnlyShowTheState_WhenTheServerDoesNotSayWhoAsked()
    {
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with
        {
            RequestedByUserId = Guid.Empty,
            RequestedByName = null
        };
        SetTitle(Details(canRequest: false, request: request));
        using var ctx = CreateContext();

        var cut = RenderTitlePage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("StatusPending"));
        cut.FindAll("[data-testid='external-title-requested-by']").Should().BeEmpty();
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
    public void Discover_ShouldOfferTheWishesInTheMenuOfACard()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Flow"));

        cut.ClickMenuItem("AddToWishes");

        cut.WaitForAssertion(() => cut.MenuItems().Should().Contain("RemoveFromWishes"));
        Collections(ctx).Received(1).AddWishAsync(MediaType.Movie, "5", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldAskTheRowsOfTheTabShownOnly_AndEachTabOnce()
    {
        _service.GetDiscoveryRowsAsync(MediaType.Movie, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("1", "Movie 1")] }
        ]);
        _service.GetDiscoveryRowsAsync(MediaType.Serie, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Upcoming, Items = [DiscoveryTestSetup.Title("2", "Show 1") with { MediaType = MediaType.Serie }] }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll("a.stub-card").Select(a => a.TextContent).Should().Equal("Movie 1"));
        cut.Find("[data-testid='discover-rows-movies']");
        _service.DidNotReceive().GetDiscoveryRowsAsync(MediaType.Serie, Arg.Any<CancellationToken>());
        _service.DidNotReceive().GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());

        Choose(cut, "Series");

        cut.WaitForAssertion(() => cut.FindAll("a.stub-card").Select(a => a.TextContent).Should().Equal("Show 1"));
        cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("RowUpcoming");

        Choose(cut, "Movies");

        cut.WaitForAssertion(() => cut.FindAll("a.stub-card").Select(a => a.TextContent).Should().Equal("Movie 1"));
        _service.Received(1).GetDiscoveryRowsAsync(MediaType.Movie, Arg.Any<CancellationToken>());
        _service.Received(1).GetDiscoveryRowsAsync(MediaType.Serie, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldPutTheTabInTheAddress_AndRememberItOnTheDevice()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var storage = ctx.Services.GetRequiredService<IDeviceStorageService>();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions [role=radio]").Should().HaveCount(3));

        Choose(cut, "Music");

        navigation.Uri.Should().EndWith("?kind=music");
        storage.Received(1).Set(PreferenceKeys.DISCOVER_KIND, "music");
        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-music']"));
    }

    [Test]
    public void Discover_ShouldOpenTheTabOfTheAddress_BeforeTheOneOfTheDevice()
    {
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IDeviceStorageService>().Get(PreferenceKeys.DISCOVER_KIND, Arg.Any<string?>()).Returns("music");
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/discover?kind=series");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-series']"));
        cut.Find(".k7-button-group-item--active").TextContent.Trim().Should().Be("Series");
        _service.DidNotReceive().GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldOpenTheTabTheDeviceRemembers_WhenTheAddressNamesNone()
    {
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IDeviceStorageService>().Get(PreferenceKeys.DISCOVER_KIND, Arg.Any<string?>()).Returns("music");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-music']"));
        _service.DidNotReceive().GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>());
        _service.Received(1).GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldOpenTheFirstTab_WhenTheRememberedOneIsNoLongerSuggested()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = true
        });
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IDeviceStorageService>().Get(PreferenceKeys.DISCOVER_KIND, Arg.Any<string?>()).Returns("movies");
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/discover?kind=movies");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-series']"));
    }

    [Test]
    public void Discover_ShouldNotOfferTheWishesInTheMenu_WhenTheAccountMayNotKeepCollections()
    {
        _wishes = false;
        _service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow")] }
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.MenuItems().Should().Equal("Open"));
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

        cut.WaitForAssertion(() => cut.FindAll(".k7-button-group-item").Select(item => item.TextContent.Trim()).Should().Equal("Movies", "Series"));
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

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-music']"));
        cut.FindAll(".k7-button-group-item").Should().BeEmpty();
        _service.DidNotReceive().GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>());
        _service.Received(1).GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>());
        cut.Find("[data-testid='discover-browse']").GetAttribute("href").Should().StartWith("/discover/browse?type=", "music can be browsed too");
    }

    [Test]
    public void Discover_ShouldWriteTheTabToTheAddressAtOnce_InPlace_WhenTheAddressNamesNone()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<BunitNavigationManager>();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-movies']"));
        navigation.Uri.Should().EndWith("/?kind=movies");
        navigation.History.Should().ContainSingle().Which.Options.ReplaceHistoryEntry.Should().BeTrue("the tab adds no entry to the history");
        _service.Received(1).GetDiscoveryRowsAsync(MediaType.Movie, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldWriteTheTabTheDeviceRemembers_ToTheAddress()
    {
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IDeviceStorageService>().Get(PreferenceKeys.DISCOVER_KIND, Arg.Any<string?>()).Returns("music");
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-music']"));
        navigation.Uri.Should().EndWith("/?kind=music");
    }

    [Test]
    public void Discover_ShouldCorrectTheAddress_WhenItNamesAKindTheAccountDoesNotHave_AndKeepTheSearch()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            SerieDiscoverEnabled = true
        });
        _service.SearchExternalTitlesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ExternalTitleDto>)[]);
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/discover?kind=movies&q=dune");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => navigation.Uri.Should().Contain("kind=series").And.Contain("q=dune"));
    }

    [Test]
    public void Discover_ShouldLeaveTheAddressAlone_WhenItAlreadyNamesTheTab()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/discover?kind=series");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discover-rows-series']"));
        navigation.History.Should().ContainSingle("only the navigation of the test is there");
    }

    [TestCase(MediaType.Movie, "movies", "/discover/browse?genre=18")]
    [TestCase(MediaType.Serie, "series", "/discover/browse?type=series&genre=18")]
    public void Discover_ShouldShowTheGenresOfTheTab_EachLeadingToTheBrowseViewFilteredOnIt(MediaType mediaType, string kind, string expected)
    {
        _service.GetDiscoveryRowsAsync(mediaType, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.GenreShortcuts,
                Genres = [new ExternalGenreDto { Id = "18", Name = "Drame" }, new ExternalGenreDto { Id = "35", Name = "Comédie" }]
            },
            new DiscoveryRowDto { Kind = DiscoveryRowKinds.Trending, Items = [DiscoveryTestSetup.Title("5", "Flow") with { MediaType = mediaType }] }
        ]);
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"/discover?kind={kind}");

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("RowGenreShortcuts", "RowTrending"));
        cut.FindAll("[data-testid='discover-genres'] .k7-category-card__title").Select(t => t.TextContent)
            .Should().Equal("Drame", "Comédie");
        cut.FindAll("[data-testid='discover-genres'] a.stub-card").Should().BeEmpty("the genres list no title");

        cut.Find("[data-testid='discover-genre-18']").Click();

        navigation.Uri.Should().EndWith(expected);
    }
}
