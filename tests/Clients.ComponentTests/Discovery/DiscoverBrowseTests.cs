using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class DiscoverBrowseTests
{
    private IDiscoveryService _service = null!;
    private List<ExternalBrowseRequest> _asked = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _asked = [];
    }

    private BunitContext CreateContext(string? address = null)
    {
        var ctx = DiscoveryTestSetup.CreateContext(_service);
        if (address is not null)
            ctx.Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        return ctx;
    }

    /// <summary>The provider has <paramref name="pages"/> pages of two titles each.</summary>
    private void SetPages(int pages, Guid? catalogMediaId = null) =>
        _service.BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<ExternalBrowseRequest>();
                _asked.Add(request);
                return new ExternalBrowsePageDto
                {
                    Page = request.Page,
                    HasMore = request.Page < pages,
                    Items =
                    [
                        DiscoveryTestSetup.Title($"{request.Page}1", $"Title {request.Page}.1") with { CatalogMediaId = catalogMediaId },
                        DiscoveryTestSetup.Title($"{request.Page}2", $"Title {request.Page}.2")
                    ]
                };
            });

    private static IReadOnlyList<string> Cards(IRenderedComponent<DiscoverBrowsePage> cut) =>
        [.. cut.FindAll("a.stub-card").Select(a => a.TextContent)];

    [Test]
    public void Browse_ShouldSayThePageIsOff_AndAskNothing_WhenDiscoverIsDisabled()
    {
        _service = DiscoveryTestSetup.CreateService(discover: false);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DisabledTitle"));
        _service.DidNotReceive().BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Browse_ShouldListPopularMovies_WhenOpenedBare()
    {
        SetPages(1);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Title 1.1", "Title 1.2"));
        _asked.Should().ContainSingle().Which.Should().BeEquivalentTo(new ExternalBrowseRequest());
        _service.Received(1).GetExternalGenresAsync(MediaType.Movie, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Browse_ShouldReadSeveralPagesAtFirst_SoTheFirstScreenScrolls()
    {
        SetPages(10);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(6));
        _asked.Select(r => r.Page).Should().Equal(1, 2, 3);
    }

    [Test]
    public void Browse_ShouldLoadTheNextPage_WhenTheEndOfTheGridIsNear()
    {
        SetPages(4);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverBrowsePage>();
        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(6));

        cut.Find(".stub-near-end").Click();

        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(8));
        Cards(cut)[^1].Should().Be("Title 4.2");

        // The provider has nothing after the fourth page.
        cut.Find(".stub-near-end").Click();
        _asked.Select(r => r.Page).Should().Equal(1, 2, 3, 4);
    }

    [Test]
    public void Browse_ShouldReadFurther_ToMakeUpForTheTitlesAPageLeftOut()
    {
        // The first page hides three titles, every page brings one: three more pages pay back.
        _service.BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<ExternalBrowseRequest>();
                _asked.Add(request);
                return new ExternalBrowsePageDto
                {
                    Page = request.Page,
                    HasMore = true,
                    Hidden = request.Page == 1 ? 3 : 0,
                    Items = [DiscoveryTestSetup.Title($"{request.Page}", $"Title {request.Page}")]
                };
            });
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(6));
        _asked.Select(r => r.Page).Should().Equal(1, 2, 3, 4, 5, 6);
    }

    [Test]
    public void Browse_ShouldStopMakingUp_WhenEveryPageComesBackEmpty()
    {
        _service.BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _asked.Add(call.Arg<ExternalBrowseRequest>());
                return new ExternalBrowsePageDto { Page = call.Arg<ExternalBrowseRequest>().Page, HasMore = true, Hidden = 20 };
            });
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().HaveCount(8));
        _asked.Should().HaveCount(8);
    }

    [Test]
    public void Browse_ShouldShowATitleOnce_WhenTheProviderListsItOnTwoPages()
    {
        _service.BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExternalBrowsePageDto
            {
                Page = call.Arg<ExternalBrowseRequest>().Page,
                HasMore = call.Arg<ExternalBrowseRequest>().Page < 2,
                Items = [DiscoveryTestSetup.Title("1", "Same")]
            });
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Same"));
    }

    [Test]
    public void Browse_ShouldFollowTheFiltersOfItsAddress()
    {
        SetPages(1);
        _service.GetExternalGenresAsync(MediaType.Serie, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ExternalGenreDto>)
        [
            new ExternalGenreDto { Id = "18", Name = "Drama" },
            new ExternalGenreDto { Id = "35", Name = "Comedy" }
        ]);
        using var ctx = CreateContext("/discover/browse?type=series&genreName=drama&period=upcoming&year=2025&sort=rating&dir=asc");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        _asked[0].Should().BeEquivalentTo(new ExternalBrowseRequest
        {
            MediaType = MediaType.Serie,
            GenreId = "18",
            Period = ExternalBrowsePeriod.Upcoming,
            Year = 2025,
            Sort = ExternalBrowseSort.Rating,
            Descending = false
        });
    }

    [TestCase(MediaType.Movie, "18")]
    [TestCase(MediaType.Serie, "10765")]
    [TestCase(MediaType.MusicAlbum, "hip hop")]
    public void Browse_ShouldOpenFilteredOnTheGenre_OfACardOfTheDiscoverPage(MediaType mediaType, string genreId)
    {
        SetPages(1);
        var genre = new ExternalGenreDto { Id = genreId, Name = "Genre" };
        _service.GetExternalGenresAsync(mediaType, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalGenreDto>)[new ExternalGenreDto { Id = "1", Name = "Other" }, genre]);
        using var ctx = CreateContext(K7.Clients.Shared.UI.Components.Discovery.DiscoverGenreRow.Href(mediaType, genre));

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().NotBeEmpty());
        _asked[0].MediaType.Should().Be(mediaType);
        _asked[0].GenreId.Should().Be(genreId);
    }

    [Test]
    public void Browse_ShouldIgnoreAGenreTheProviderDoesNotHave()
    {
        SetPages(1);
        using var ctx = CreateContext("/discover/browse?genre=999");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        _asked[0].GenreId.Should().BeNull();
    }

    [Test]
    public async Task Browse_ShouldStartAgain_AndWriteItsAddress_WhenAFilterChanges()
    {
        SetPages(1);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverBrowsePage>();
        cut.WaitForAssertion(() => _asked.Should().ContainSingle());

        var sort = cut.FindComponent<K7Select<DiscoverBrowseSortChoice>>();
        sort.Instance.Value.Should().Be(new DiscoverBrowseSortChoice(ExternalBrowseSort.Popularity, true));
        await cut.InvokeAsync(() => sort.Instance.ValueChanged.InvokeAsync(
            new DiscoverBrowseSortChoice(ExternalBrowseSort.ReleaseDate, false)));

        cut.WaitForAssertion(() => _asked.Should().HaveCount(2));
        _asked[^1].Should().BeEquivalentTo(new ExternalBrowseRequest { Sort = ExternalBrowseSort.ReleaseDate, Descending = false });
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/discover/browse?sort=releasedate&dir=asc");
    }

    [Test]
    public async Task Browse_ShouldKeepTheGenreByItsName_WhenSwitchingToSeries()
    {
        SetPages(1);
        _service.GetExternalGenresAsync(MediaType.Movie, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalGenreDto>)[new ExternalGenreDto { Id = "18", Name = "Drama" }]);
        _service.GetExternalGenresAsync(MediaType.Serie, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalGenreDto>)[new ExternalGenreDto { Id = "10765", Name = "Drama" }]);
        using var ctx = CreateContext("/discover/browse?genre=18");
        var cut = ctx.Render<DiscoverBrowsePage>();
        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        _asked[0].GenreId.Should().Be("18");

        var kinds = cut.FindComponent<K7ButtonGroup<MediaType>>();
        await cut.InvokeAsync(() => kinds.Instance.ValueChanged.InvokeAsync(MediaType.Serie));

        cut.WaitForAssertion(() => _asked.Should().HaveCount(2));
        _asked[1].MediaType.Should().Be(MediaType.Serie);
        _asked[1].GenreId.Should().Be("10765");
    }

    [Test]
    public void Browse_ShouldLeadToTheCatalog_ForATitleTheServerHas()
    {
        var mediaId = Guid.NewGuid();
        SetPages(1, mediaId);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(2));
        var links = cut.FindAll("a.stub-card").Select(a => a.GetAttribute("href")).ToList();
        links.Should().Equal($"/movies/{mediaId}", "/discover/movies/12");
        cut.FindComponents<K7.Clients.Shared.UI.Components.Discovery.MediaRequestStatusChip>()
            .Should().ContainSingle().Which.Instance.Status.Should().Be(MediaRequestStatus.Available);
    }

    [Test]
    public void Browse_ShouldShowAnEmptyState_WhenNothingMatches()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
    }

    private void SetMusicSuggested(bool suggested) =>
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            MovieDiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = suggested
        });

    private static IReadOnlyList<string?> Selects(IRenderedComponent<DiscoverBrowsePage> cut) =>
        [
            .. cut.FindComponents<K7Select<string>>().Select(s => s.Instance.AriaLabel),
            .. cut.FindComponents<K7Select<int>>().Select(s => s.Instance.AriaLabel),
            .. cut.FindComponents<K7Select<ExternalBrowsePeriod>>().Select(s => s.Instance.AriaLabel),
            .. cut.FindComponents<K7Select<DiscoverBrowseSortChoice>>().Select(s => s.Instance.AriaLabel)
        ];

    [TestCase(true)]
    [TestCase(false)]
    public void Browse_ShouldOfferMusic_OnlyWhenItIsSuggestedToTheAccount(bool suggested)
    {
        SetMusicSuggested(suggested);
        SetPages(1);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        var kinds = cut.FindComponent<K7ButtonGroup<MediaType>>().Instance.Options.Select(o => o.Value);
        if (suggested)
            kinds.Should().Equal(MediaType.Movie, MediaType.Serie, MediaType.MusicAlbum);
        else
            kinds.Should().Equal(MediaType.Movie, MediaType.Serie);
    }

    [Test]
    public void Browse_ShouldShowTheFiltersOfEachKind_AndHideTheOthers()
    {
        SetPages(1);
        using var ctx = CreateContext("/discover/browse?type=albums");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        Selects(cut).Should().BeEquivalentTo("Genre", "ReleaseKind", "Decade", "Sort");
        Selects(cut).Should().NotContain(["Period", "Year"]);

        using var movies = CreateContext("/discover/browse");
        var moviePage = movies.Render<DiscoverBrowsePage>();
        moviePage.WaitForAssertion(() => _asked.Should().HaveCount(2));
        Selects(moviePage).Should().BeEquivalentTo("Genre", "Period", "Year", "Sort");
    }

    [Test]
    public void Browse_ShouldOfferAlbumsNoOrderButTheDate()
    {
        SetPages(1);
        using var ctx = CreateContext("/discover/browse?type=albums&sort=popularity");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        _asked[0].Sort.Should().Be(ExternalBrowseSort.ReleaseDate, "the music provider knows no popularity");
        var sort = cut.FindComponent<K7Select<DiscoverBrowseSortChoice>>();
        sort.FindComponents<K7SelectItem<DiscoverBrowseSortChoice>>().Select(i => i.Instance.Value)
            .Should().Equal(DiscoverBrowseSortChoice.Music);
    }

    [Test]
    public void Browse_ShouldFollowTheFiltersOfAlbumsInItsAddress_AndReadOnePageFirst()
    {
        SetPages(10);
        _service.GetExternalGenresAsync(MediaType.MusicAlbum, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalGenreDto>)[new ExternalGenreDto { Id = "rock", Name = "Rock" }]);
        using var ctx = CreateContext("/discover/browse?type=albums&genre=rock&kind=ep&decade=1990&dir=asc");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => Cards(cut).Should().HaveCount(2));
        _asked.Should().ContainSingle("a page of albums is a hundred of them, from a provider that takes one call a second");
        _asked[0].Should().BeEquivalentTo(new ExternalBrowseRequest
        {
            MediaType = MediaType.MusicAlbum,
            GenreId = "rock",
            ReleaseKind = MusicReleaseKinds.Ep,
            Decade = 1990,
            Sort = ExternalBrowseSort.ReleaseDate,
            Descending = false
        });
    }

    [Test]
    public void Browse_ShouldListMovies_WhenAnAddressOfAlbumsIsOpenedWithoutMusic()
    {
        SetMusicSuggested(false);
        SetPages(1);
        using var ctx = CreateContext("/discover/browse?type=albums&kind=ep&decade=1990");

        var cut = ctx.Render<DiscoverBrowsePage>();

        cut.WaitForAssertion(() => _asked.Should().ContainSingle());
        _asked[0].MediaType.Should().Be(MediaType.Movie);
        _asked[0].ReleaseKind.Should().BeNull();
        _asked[0].Decade.Should().BeNull();
    }

    [Test]
    public async Task Browse_ShouldDropTheFiltersOfMovies_AndWriteItsAddress_WhenSwitchingToMusic()
    {
        SetPages(1);
        using var ctx = CreateContext("/discover/browse?period=upcoming&year=2025");
        var cut = ctx.Render<DiscoverBrowsePage>();
        cut.WaitForAssertion(() => _asked.Should().ContainSingle());

        var kinds = cut.FindComponent<K7ButtonGroup<MediaType>>();
        await cut.InvokeAsync(() => kinds.Instance.ValueChanged.InvokeAsync(MediaType.MusicAlbum));
        cut.WaitForAssertion(() => _asked.Should().HaveCount(2));
        var decade = cut.FindComponents<K7Select<int>>().Single(s => s.Instance.AriaLabel == "Decade");
        await cut.InvokeAsync(() => decade.Instance.ValueChanged.InvokeAsync(1980));

        cut.WaitForAssertion(() => _asked.Should().HaveCount(3));
        _asked[^1].Should().BeEquivalentTo(new ExternalBrowseRequest
        {
            MediaType = MediaType.MusicAlbum,
            Decade = 1980,
            Sort = ExternalBrowseSort.ReleaseDate
        });
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/discover/browse?type=albums&decade=1980");
    }

    [Test]
    public void Routes_ShouldReadBackTheFiltersOfAlbums()
    {
        var query = new DiscoverBrowseQuery
        {
            MediaType = MediaType.MusicAlbum,
            GenreId = "hip hop",
            ReleaseKind = MusicReleaseKinds.Single,
            Decade = 2000,
            Sort = ExternalBrowseSort.ReleaseDate,
            Descending = false
        };

        var href = DiscoverBrowseRoutes.Href(query);

        href.Should().Be("/discover/browse?type=albums&genre=hip%20hop&kind=single&decade=2000&dir=asc");
        DiscoverBrowseRoutes.Parse("https://k7.test" + href).Should().BeEquivalentTo(query);
        DiscoverBrowseRoutes.Parse("https://k7.test/discover/browse?type=artists&kind=other").Should().BeEquivalentTo(new DiscoverBrowseQuery());
    }

    [Test]
    public void Routes_ShouldWriteOnlyWhatDiffersFromTheBareView()
    {
        DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery()).Should().Be("/discover/browse");
        DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery
        {
            MediaType = MediaType.Serie,
            GenreName = "Science Fiction",
            Period = ExternalBrowsePeriod.Released,
            Year = 1999,
            Sort = ExternalBrowseSort.Rating,
            Descending = false
        }).Should().Be("/discover/browse?type=series&genreName=Science%20Fiction&period=released&year=1999&sort=rating&dir=asc");
    }

    [Test]
    public void Routes_ShouldReadBackWhatTheyWrote_AndIgnoreWhatTheyDoNotKnow()
    {
        var query = new DiscoverBrowseQuery
        {
            MediaType = MediaType.Serie,
            GenreId = "18",
            Period = ExternalBrowsePeriod.Upcoming,
            Year = 2027,
            Sort = ExternalBrowseSort.ReleaseDate,
            Descending = false
        };

        DiscoverBrowseRoutes.Parse("https://k7.test" + DiscoverBrowseRoutes.Href(query)).Should().BeEquivalentTo(query);
        DiscoverBrowseRoutes.Parse("https://k7.test/discover/browse?type=music&period=never&year=abc&sort=42&dir=up")
            .Should().BeEquivalentTo(new DiscoverBrowseQuery());
    }
}
