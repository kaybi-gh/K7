using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>Artists and albums on the pages that show what the server does not have.</summary>
[TestFixture]
public class MusicDiscoveryPagesTests
{
    private const string ArtistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string AlbumId = "48117b90-a16e-34ca-a514-19c702df1158";

    private IDiscoveryService _service = null!;
    private IK7Snackbar _snackbar = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _snackbar = Substitute.For<IK7Snackbar>();
        _service.SearchExternalTitlesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalTitleDto>)[DiscoveryTestSetup.Title("603", "The Matrix")]);
        _service.SearchExternalMusicAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalTitleDto>)[Artist(), Album(AlbumId, "Discovery")]);
    }

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service, _snackbar);

    private static ExternalTitleDto Artist() =>
        new() { MediaType = MediaType.MusicArtist, ExternalId = ArtistId, Title = "Daft Punk" };

    private static ExternalTitleDto Album(string id, string title, string kind = MusicReleaseKinds.Album) =>
        new()
        {
            MediaType = MediaType.MusicAlbum,
            ExternalId = id,
            Title = title,
            ReleaseYear = 2001,
            Subtitle = "Daft Punk",
            ReleaseKind = kind,
            ArtistExternalId = ArtistId
        };

    private static ExternalTitleDetailsDto ArtistDetails(
        bool canRequest = true, MediaRequestDto? request = null, Guid? catalogMediaId = null, IReadOnlyList<string>? rights = null) =>
        new()
        {
            MediaType = MediaType.MusicArtist,
            ExternalId = ArtistId,
            Title = "Daft Punk",
            CanRequest = canRequest,
            RequestRights = rights ?? MediaRequestRights.Music,
            Request = request,
            RequestStatus = request?.Status,
            CatalogMediaId = catalogMediaId,
            Releases =
            [
                Album("a1", "Discovery"),
                Album("a2", "Homework"),
                Album("e1", "Musique Vol. 1", MusicReleaseKinds.Ep),
                Album("o1", "Alive 2007", MusicReleaseKinds.Other)
            ]
        };

    private static MediaRequestDto ArtistRequest(MediaRequestStatus status, int albums, int available) =>
        DiscoveryTestSetup.Request(ArtistId, "Daft Punk", status) with
        {
            MediaType = MediaType.MusicArtist,
            AlbumCount = albums,
            AvailableAlbumCount = available
        };

    private IRenderedComponent<ExternalTitlePage> RenderPage(BunitContext ctx, string kind, string id) =>
        ctx.Render<ExternalTitlePage>(parameters => parameters
            .Add(page => page.Kind, kind)
            .Add(page => page.ExternalId, id));

    private static Task SearchAsync(IRenderedComponent<DiscoverPage> cut, string query) =>
        cut.InvokeAsync(() => cut.FindComponent<K7TextField<string>>().Instance.OnDebounceIntervalElapsed.InvokeAsync(query));

    private static void Choose(IRenderedComponent<DiscoverPage> cut, string tab) =>
        cut.FindAll(".discover-page__actions [role=radio]").Single(option => option.TextContent.Trim() == tab).Click();

    private static IReadOnlyList<string> Cards<TComponent>(IRenderedComponent<TComponent> cut)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        [.. cut.FindAll("a.stub-card").Select(card => card.TextContent)];

    [Test]
    public async Task Discover_ShouldSearchMoviesSeriesAndMusic_WhenNoKindIsChosen()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        await SearchAsync(cut, "daft");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("The Matrix", "Daft Punk", "Discovery"));
        cut.FindAll("a.stub-card").Select(card => card.GetAttribute("href")).Should().Equal(
            "/discover/movies/603", $"/discover/artists/{ArtistId}", $"/discover/albums/{AlbumId}");
        cut.FindAll(".stub-card-info").Select(info => info.TextContent).Should().Contain("Daft Punk", "an album shows its artist");
    }

    [Test]
    public async Task Discover_ShouldOnlyAskTheSourceOfTheChosenKind()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        Choose(cut, "TabMusic");
        await SearchAsync(cut, "daft");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Daft Punk", "Discovery"));
        await _service.DidNotReceive().SearchExternalTitlesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        cut.Markup.Should().NotContain("/discover/browse", "the Browse view lists movies and series only");

        // Changing the kind searches again, at the other source.
        Choose(cut, "TabMovies");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("The Matrix"));
        await _service.Received(1).SearchExternalMusicAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Discover_ShouldKeepTheSearchInTheAddress_AndFindItAgainWhenThePageComesBack()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        await SearchAsync(cut, "matrix");

        cut.WaitForAssertion(() => Cards(cut).Should().Contain("The Matrix"));
        navigation.Uri.Should().EndWith("?q=matrix");

        // The page is opened again at that address, as coming back from the page of a title does.
        var back = ctx.Render<DiscoverPage>();

        back.WaitForAssertion(() => Cards(back).Should().Contain("The Matrix"));
    }

    [Test]
    public void Discover_ShouldNotSayNoResult_BeforeWhatIsTypedWasSearched()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        // The field holds the text at once; the search starts a moment later.
        cut.Find(".discover-page__input input").Input("matrix");

        cut.Markup.Should().NotContain("NoResults");
    }

    [Test]
    public async Task Discover_ShouldKeepTheMusic_WhenTheSourceOfMoviesFails()
    {
        _service.SearchExternalTitlesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ExternalTitleDto>>>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        await SearchAsync(cut, "daft");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Daft Punk", "Discovery"));
    }

    [Test]
    public async Task Discover_ShouldShowTheMoviesFound_WithoutWaitingForTheMusic()
    {
        var music = new TaskCompletionSource<IReadOnlyList<ExternalTitleDto>>();
        _service.SearchExternalMusicAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(music.Task);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        var searching = SearchAsync(cut, "matrix");

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("The Matrix"));
        cut.FindAll("[data-testid='discover-results-pending']").Should().HaveCount(1, "the music is still being searched");

        music.SetResult([Artist()]);
        await searching;
        cut.WaitForAssertion(() => Cards(cut).Should().Equal("The Matrix", "Daft Punk"));
        cut.FindAll("[data-testid='discover-results-pending']").Should().BeEmpty();
    }

    [Test]
    public async Task Discover_ShouldShowWhatWasFoundKindByKind_EachUnderItsName()
    {
        _service.SearchExternalTitlesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ExternalTitleDto>)
        [
            DiscoveryTestSetup.Title("603", "The Matrix"),
            DiscoveryTestSetup.Title("1399", "Matrix the series") with { MediaType = MediaType.Serie },
            DiscoveryTestSetup.Title("604", "The Matrix Reloaded")
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<DiscoverPage>();
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__actions").Should().HaveCount(1));

        await SearchAsync(cut, "matrix");

        cut.WaitForAssertion(() => cut.FindAll(".discover-page__results").Select(s => s.GetAttribute("data-testid")).Should().Equal(
            "discover-results-movies", "discover-results-series", "discover-results-artists", "discover-results-albums"));
        string[] In(string section) =>
            [.. cut.Find($"[data-testid='discover-results-{section}']").QuerySelectorAll("a.stub-card").Select(card => card.TextContent)];
        In("movies").Should().Equal("The Matrix", "The Matrix Reloaded");
        In("series").Should().Equal("Matrix the series");
        In("artists").Should().Equal("Daft Punk");
        In("albums").Should().Equal("Discovery");
        cut.FindAll(".discover-page__grid").Should().BeEmpty("with every kind shown, each one is a row to scroll");

        // A kind chosen alone shows in full, with how many titles were found.
        Choose(cut, "TabMusic");
        cut.WaitForAssertion(() => cut.FindAll(".discover-page__results").Select(s => s.GetAttribute("data-testid")).Should().Equal(
            "discover-results-artists", "discover-results-albums"));
        cut.FindAll(".discover-page__grid").Should().HaveCount(2);
        cut.Find("[data-testid='discover-results-albums'] .discover-page__results-count").TextContent.Should().Be("1");
    }

    [Test]
    public void Discover_ShouldAddTheRowsOfMusicAfterTheOthers_AndKeepThemAloneWhenMusicIsChosen()
    {
        _service.GetDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.Trending,
                Items = [.. Enumerable.Range(1, 3).Select(i => DiscoveryTestSetup.Title($"1{i}", $"Movie {i}"))]
            }
        ]);
        _service.GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)
        [
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.MusicSimilarArtists,
                Subject = "Daft Punk",
                Items = [.. Enumerable.Range(1, 3).Select(i => Artist() with { ExternalId = $"a{i}", Title = $"Artist {i}" })]
            },
            new DiscoveryRowDto
            {
                Kind = DiscoveryRowKinds.MusicGaps,
                Items = [.. Enumerable.Range(1, 3).Select(i => Album($"b{i}", $"Album {i}"))]
            }
        ]);
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".stub-carousel h2").Select(h => h.TextContent)
            .Should().Equal("RowTrending", "RowMusicSimilarArtists(Daft Punk)", "RowMusicGaps"));

        Choose(cut, "TabMusic");

        cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("RowMusicSimilarArtists(Daft Punk)", "RowMusicGaps");
        cut.Markup.Should().NotContain("Movie 1");

        Choose(cut, "TabMovies");

        cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("RowTrending");
    }

    [Test]
    public void Discover_ShouldStayUsable_WhenTheRowsOfMusicCannotBeRead()
    {
        _service.GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<DiscoveryRowDto>>>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = ctx.Render<DiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyTitle"));
    }

    [Test]
    public void ArtistPage_ShouldListTheReleasesByKind()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>()).Returns(ArtistDetails());
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "artists", ArtistId);

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").TextContent.Should().Be("Daft Punk"));
        cut.Markup.Should().Contain("KindArtist");
        cut.FindAll(".stub-carousel h2").Select(h => h.TextContent).Should().Equal("ReleasesAlbums", "ReleasesEps", "ReleasesOther");
        cut.Find("[data-testid=artist-releases-album]").QuerySelectorAll("a.stub-card").Select(a => a.TextContent)
            .Should().Equal("Discovery", "Homework");
        cut.Find("[data-testid=artist-releases-album] a.stub-card").GetAttribute("href").Should().Be("/discover/albums/a1");
    }

    [Test]
    public void ArtistPage_ShouldAskWhichKindsOfRelease_BeforeItSendsTheRequest()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>()).Returns(ArtistDetails());
        MediaRequestOptions? sent = null;
        _service.CreateArtistRequestAsync(ArtistId, Arg.Do<MediaRequestOptions>(options => sent = options), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(ArtistRequest(MediaRequestStatus.Approved, 3, 0), null));
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));
        cut.FindAll("[data-testid=artist-options]").Should().BeEmpty();

        cut.Find("[data-testid=external-title-request]").Click();

        cut.Find("[data-testid=artist-option-album] input").HasAttribute("checked").Should().BeTrue("albums are asked for unless said otherwise");
        cut.Find("[data-testid=artist-option-ep] input").HasAttribute("checked").Should().BeFalse();
        _service.DidNotReceive().CreateArtistRequestAsync(Arg.Any<string>(), Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>());
        var focus = ctx.Services.GetRequiredService<ISpatialNavService>();
        cut.WaitForAssertion(() => focus.Received(1).FocusFirstAsync("[data-testid='artist-options'] .focusable"));

        cut.Find("[data-testid=artist-option-ep] input").Change(true);
        cut.Find("[data-testid=artist-options-send]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSent", K7Severity.Success, Arg.Any<string?>()));
        sent!.ReleaseKinds.Should().Equal(MusicReleaseKinds.Album, MusicReleaseKinds.Ep);
        cut.FindAll("[data-testid=artist-options]").Should().BeEmpty();
        cut.WaitForAssertion(() => focus.Received(1).FocusFirstAsync(
            "[data-testid='external-title-request'], [data-tv-scroll-zone='actions'] .focusable"));
    }

    [Test]
    public void ArtistPage_ShouldSendTheFollow_AndOfferToLeaveWhatIsOutAlone()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>()).Returns(ArtistDetails());
        MediaRequestOptions? sent = null;
        _service.CreateArtistRequestAsync(ArtistId, Arg.Do<MediaRequestOptions>(options => sent = options), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(ArtistRequest(MediaRequestStatus.Pending, 0, 0), null));
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));
        cut.Find("[data-testid=external-title-request]").Click();
        cut.FindAll("[data-testid=artist-option-upcoming-only]").Should().BeEmpty("it only means something with a follow");

        cut.Find("[data-testid=artist-option-follow] input").Change(true);
        cut.Markup.Should().Contain("FollowHint");
        cut.Find("[data-testid=artist-option-upcoming-only] input").Change(true);
        cut.Find("[data-testid=artist-options-send]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>()));
        sent!.FollowNewReleases.Should().BeTrue();
        sent.SkipBackCatalog.Should().BeTrue();
    }

    [Test]
    public void ArtistPage_ShouldOfferNoFollow_WhenTheRightsOfTheAccountLeaveItOut()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails(rights: [MediaRequestRights.MusicDiscography, MediaRequestRights.MusicAlbum]));
        MediaRequestOptions? sent = null;
        _service.CreateArtistRequestAsync(ArtistId, Arg.Do<MediaRequestOptions>(options => sent = options), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(ArtistRequest(MediaRequestStatus.Pending, 0, 0), null));
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));

        cut.Find("[data-testid=external-title-request]").Click();

        cut.FindAll("[data-testid=artist-option-follow]").Should().BeEmpty();
        cut.FindAll("[data-testid=artist-option-follow-only]").Should().BeEmpty();
        cut.Find("[data-testid=artist-options-send]").Click();
        cut.WaitForAssertion(() => sent.Should().NotBeNull());
        sent!.FollowNewReleases.Should().BeFalse();
    }

    [Test]
    public void ArtistPage_ShouldOnlyFollowWhatComesNext_WhenTheAccountHasNoRightToTheDiscography()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails(rights: [MediaRequestRights.MusicFollow]));
        MediaRequestOptions? sent = null;
        _service.CreateArtistRequestAsync(ArtistId, Arg.Do<MediaRequestOptions>(options => sent = options), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(ArtistRequest(MediaRequestStatus.Pending, 0, 0), null));
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));

        cut.Find("[data-testid=external-title-request]").Click();

        cut.FindAll("[data-testid=artist-option-follow]").Should().BeEmpty("the follow is the only choice");
        cut.Find("[data-testid=artist-option-follow-only]").TextContent.Should().Contain("FollowOnlyHint");
        cut.Find("[data-testid=artist-options-send]").Click();
        cut.WaitForAssertion(() => sent.Should().NotBeNull());
        sent!.FollowNewReleases.Should().BeTrue();
        sent.SkipBackCatalog.Should().BeTrue();
    }

    [Test]
    public void ArtistPage_ShouldSayTheArtistIsFollowed_AndStopTheFollow()
    {
        var request = ArtistRequest(MediaRequestStatus.Available, 2, 2) with { FollowNewReleases = true };
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails(canRequest: false, request) with { CanUnfollow = true });
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=artist-following]").TextContent.Should().Contain("Following"));

        cut.Find("[data-testid=artist-unfollow]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("Unfollowed", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(1).UnfollowArtistAsync(request.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void ArtistPage_ShouldNotOfferToStopAFollow_ToSomeoneWhoMayNot()
    {
        var request = ArtistRequest(MediaRequestStatus.Available, 2, 2) with { FollowNewReleases = true };
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails(canRequest: false, request));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "artists", ArtistId);

        cut.WaitForAssertion(() => cut.Find("[data-testid=artist-following]"));
        cut.FindAll("[data-testid=artist-unfollow]").Should().BeEmpty();
    }

    [Test]
    public void ArtistPage_ShouldNotSendARequestForNothing()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>()).Returns(ArtistDetails());
        using var ctx = CreateContext();
        var cut = RenderPage(ctx, "artists", ArtistId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));
        cut.Find("[data-testid=external-title-request]").Click();

        cut.Find("[data-testid=artist-option-album] input").Change(false);

        cut.Find("[data-testid=artist-options-send]").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void ArtistPage_ShouldSayHowManyAlbumsArrived_AndLeadToTheArtistOfTheCatalog()
    {
        var catalogId = Guid.NewGuid();
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails(canRequest: false, ArtistRequest(MediaRequestStatus.Available, 4, 1), catalogId));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "artists", ArtistId);

        cut.WaitForAssertion(() => cut.Find("[data-testid=artist-request-albums]").TextContent.Trim().Should().Be("AlbumsProgress(1,4)"));
        cut.Markup.Should().Contain($"/music/artists/{catalogId}");
        cut.FindAll("[data-testid=external-title-request]").Should().BeEmpty();
    }

    [Test]
    public void AlbumPage_ShouldShowItsArtistItsKindAndItsTracks_AndRequestItInOneClick()
    {
        _service.GetExternalTitleAsync(MediaType.MusicAlbum, AlbumId, Arg.Any<CancellationToken>()).Returns(new ExternalTitleDetailsDto
        {
            MediaType = MediaType.MusicAlbum,
            ExternalId = AlbumId,
            Title = "Musique Vol. 1",
            Subtitle = "Daft Punk",
            ArtistExternalId = ArtistId,
            ReleaseKind = MusicReleaseKinds.Ep,
            CanRequest = true,
            Tracks =
            [
                new ExternalTrackDto { Position = 1, Title = "Musique", DurationSeconds = 412 },
                new ExternalTrackDto { Position = 2, Title = "Da Funk" }
            ]
        });
        _service.CreateMediaRequestAsync(MediaType.MusicAlbum, AlbumId, Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request(AlbumId, "Musique Vol. 1", MediaRequestStatus.Pending), null));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "albums", AlbumId);

        cut.WaitForAssertion(() => cut.Find("[data-testid=external-album-artist]").GetAttribute("href").Should().Be($"/discover/artists/{ArtistId}"));
        cut.Markup.Should().Contain("KindEp");
        cut.FindAll(".external-title__track-title").Select(t => t.TextContent).Should().Equal("Musique", "Da Funk");
        cut.FindAll(".external-title__track-duration").Select(t => t.TextContent).Should().Equal("6:52");

        // The page of an album of the catalog, not a hero: its header, then its tracks in a table.
        cut.FindAll(".media-hero").Should().BeEmpty();
        cut.Find(".album-header .album-detail-title").TextContent.Trim().Should().Be("Musique Vol. 1");
        cut.Find(".album-tracklist table").Should().NotBeNull();
        cut.FindAll("[data-testid=album-meta] span:not([aria-hidden])").Select(fact => fact.TextContent)
            .Should().Equal("TrackCount", "6 min");

        cut.Find("[data-testid=external-title-request]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>()));
        cut.FindAll("[data-testid=artist-options]").Should().BeEmpty();
    }

    [Test]
    public void ArtistPage_ShouldScrollLikeAMediaPage_AndPointAtWhatIsUnderTheHero()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>()).Returns(ArtistDetails());
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "artists", ArtistId);

        cut.WaitForAssertion(() => cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeTrue());
        cut.Find("[data-tv-scroll-zone=main] .media-hero-scroll-hint").Should().NotBeNull();
        cut.Find("[data-tv-scroll-zone=actions] [data-testid=external-title-request]").Should().NotBeNull();
        cut.Find("[data-tv-scroll-zone=below] [data-testid=artist-releases-album]").Should().NotBeNull();
        ctx.JSInterop.Invocations["K7.TvDetailScroll.init"].Should().NotBeEmpty();
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync("[data-tv-scroll-zone='actions'] [data-initial-focus], [data-tv-scroll-zone='actions'] .focusable");
    }

    [Test]
    public void TitlePage_ShouldHaveNoScrollZoneBelow_WhenNothingIsUnderTheHero()
    {
        _service.GetExternalTitleAsync(MediaType.MusicArtist, ArtistId, Arg.Any<CancellationToken>())
            .Returns(ArtistDetails() with { Releases = [] });
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "artists", ArtistId);

        cut.WaitForAssertion(() => cut.FindAll("[data-tv-scroll-zone=main]").Should().ContainSingle());
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeFalse();
        cut.FindAll(".media-hero-scroll-hint").Should().BeEmpty();
        cut.FindAll("[data-tv-scroll-zone=below]").Should().BeEmpty();
    }

    private const string PreviewModule = "./_content/K7.Clients.Shared.UI/js/trackPreview.js";

    private void SetAlbumWithPreviews(params int[] positions)
    {
        _service.GetExternalTitleAsync(MediaType.MusicAlbum, AlbumId, Arg.Any<CancellationToken>()).Returns(new ExternalTitleDetailsDto
        {
            MediaType = MediaType.MusicAlbum,
            ExternalId = AlbumId,
            Title = "Discovery",
            Subtitle = "Daft Punk",
            Tracks =
            [
                new ExternalTrackDto { Position = 1, Title = "One More Time" },
                new ExternalTrackDto { Position = 2, Title = "Aerodynamic" },
                new ExternalTrackDto { Position = 3, Title = "Digital Love" }
            ]
        });
        _service.GetAlbumPreviewsAsync(AlbumId, Arg.Any<CancellationToken>()).Returns(new ExternalAlbumPreviewsDto
        {
            Source = "Deezer",
            Tracks = [.. positions.Select(position => new ExternalTrackPreviewDto { Position = position, Url = $"https://preview/{position}.mp3" })]
        });
    }

    private static BunitJSModuleInterop SetPreviewModule(BunitContext ctx, bool starts = true)
    {
        var module = ctx.JSInterop.SetupModule(PreviewModule);
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("play", _ => true).SetResult(starts);
        return module;
    }

    [Test]
    public void AlbumPage_ShouldLetTheTracksThatHaveAPreviewBeHeard_OneAtATime()
    {
        SetAlbumWithPreviews(1, 3);
        using var ctx = CreateContext();
        var module = SetPreviewModule(ctx);
        var player = ctx.Services.GetRequiredService<IAudioPlayerService>();
        player.PlaybackState.Returns(PlaybackState.Playing);
        player.Volume.Returns(0.5);

        var cut = RenderPage(ctx, "albums", AlbumId);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid^=track-preview-]").Select(b => b.GetAttribute("data-testid"))
            .Should().Equal("track-preview-1", "track-preview-3"));
        cut.Find("[data-testid=track-previews-source]").TextContent.Should().Contain("PreviewsSource");
        cut.FindAll("td.col-preview").Should().HaveCount(3, "the track without preview keeps its place in the column");

        cut.Find("[data-testid=track-preview-1]").Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid=track-preview-1]").GetAttribute("aria-pressed").Should().Be("true"));
        var played = module.Invocations["play"].Should().ContainSingle().Subject;
        played.Arguments[0].Should().Be("https://preview/1.mp3");
        played.Arguments[1].Should().Be(0.5);
        player.Received(1).Pause();
        cut.FindAll(".external-title__track--playing").Should().ContainSingle();

        // The same button stops it.
        cut.Find("[data-testid=track-preview-1]").Click();

        cut.WaitForAssertion(() => cut.FindAll(".external-title__track--playing").Should().BeEmpty());
        module.Invocations["stop"].Should().ContainSingle();
    }

    [Test]
    public async Task AlbumPage_ShouldPlayTheNextPreview_WhenOneEnds_AndStopAfterTheLast()
    {
        SetAlbumWithPreviews(1, 3);
        using var ctx = CreateContext();
        var module = SetPreviewModule(ctx);
        var cut = RenderPage(ctx, "albums", AlbumId);
        cut.WaitForAssertion(() => cut.FindAll("[data-testid^=track-preview-]").Should().HaveCount(2));
        cut.Find("[data-testid=track-preview-1]").Click();
        cut.WaitForAssertion(() => module.Invocations["play"].Should().ContainSingle());

        await cut.Instance.OnPreviewEnded();

        cut.WaitForAssertion(() => cut.Find("[data-testid=track-preview-3]").GetAttribute("aria-pressed").Should().Be("true"));
        module.Invocations["play"].Select(i => i.Arguments[0]).Should().Equal("https://preview/1.mp3", "https://preview/3.mp3");

        await cut.Instance.OnPreviewEnded();

        cut.WaitForAssertion(() => cut.FindAll(".external-title__track--playing").Should().BeEmpty());
        module.Invocations["play"].Should().HaveCount(2);
    }

    [Test]
    public void AlbumPage_ShouldAskThePreviewsAgain_BeforePlayingAnOldAddress()
    {
        SetAlbumWithPreviews(1);
        using var ctx = CreateContext();
        var module = SetPreviewModule(ctx);
        var clock = new MovingClock();
        var cut = ctx.Render<ExternalTitlePage>(parameters => parameters
            .Add(page => page.Kind, "albums")
            .Add(page => page.ExternalId, AlbumId));
        cut.Instance.Time = clock;
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=track-preview-1]").Should().ContainSingle());

        clock.Advance(ExternalTitlePage.PreviewFreshness + TimeSpan.FromHours(1));
        cut.Find("[data-testid=track-preview-1]").Click();

        cut.WaitForAssertion(() => module.Invocations["play"].Should().ContainSingle());
        _service.Received(2).GetAlbumPreviewsAsync(AlbumId, Arg.Any<CancellationToken>());
    }

    [Test]
    public void AlbumPage_ShouldSayThePreviewCannotBePlayed_WhenTheSoundDoesNotStart()
    {
        SetAlbumWithPreviews(1);
        using var ctx = CreateContext();
        SetPreviewModule(ctx, starts: false);
        var cut = RenderPage(ctx, "albums", AlbumId);
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=track-preview-1]").Should().ContainSingle());

        cut.Find("[data-testid=track-preview-1]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("PreviewFailed", K7Severity.Warning, Arg.Any<string?>()));
        cut.FindAll(".external-title__track--playing").Should().BeEmpty();
    }

    [Test]
    public void AlbumPage_ShouldShowItsTracksAsBefore_WhenThereIsNoPreview()
    {
        SetAlbumWithPreviews();
        using var ctx = CreateContext();

        var cut = RenderPage(ctx, "albums", AlbumId);

        cut.WaitForAssertion(() => cut.FindAll(".external-title__track-title").Should().HaveCount(3));
        cut.FindAll(".external-title__track-preview").Should().BeEmpty();
        cut.FindAll("[data-testid=track-previews-source]").Should().BeEmpty();
    }

    private sealed class MovingClock : TimeProvider
    {
        // The page read the previews by the clock of the machine before it was given this one.
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    [Test]
    public void Watchlist_ShouldSayHowFarAnArtistRequestIs_AndKeepItsOwnState()
    {
        _service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaRequestDto>)
        [
            ArtistRequest(MediaRequestStatus.Approved, 3, 1) with { CatalogMediaId = Guid.NewGuid() },
            DiscoveryTestSetup.Request(AlbumId, "Discovery", MediaRequestStatus.Pending) with
            {
                MediaType = MediaType.MusicAlbum,
                Subtitle = "Daft Punk"
            }
        ]);
        using var ctx = CreateContext();
        var cut = ctx.Render<MySpaceWatchlistPage>();
        cut.WaitForAssertion(() => cut.FindAll(".k7-button-group button").Should().NotBeEmpty());

        cut.FindAll(".k7-button-group button").First(b => b.TextContent.Trim() == "Requests").Click();

        cut.WaitForAssertion(() => Cards(cut).Should().Equal("Daft Punk", "Discovery"));
        cut.FindAll(".stub-card-info").Select(info => info.TextContent).Should().Equal("AlbumsProgress(1,3)", "Daft Punk");
        cut.Markup.Should().Contain("StatusApproved", "the server having the artist does not mean its albums arrived");
        cut.Find("a.stub-card").GetAttribute("href").Should().Be($"/discover/artists/{ArtistId}");
    }
}
