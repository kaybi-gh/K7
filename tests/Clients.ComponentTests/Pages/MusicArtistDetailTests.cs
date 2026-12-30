using Bunit.TestDoubles;
using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Players;
using K7.Clients.Shared.UI.Pages.Music;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class MusicArtistDetailTests
{
    private static readonly Guid _artistId = Guid.NewGuid();

    private IMediaService _medias = null!;
    private IK7ServerService _server = null!;

    private BunitContext CreateContext()
    {
        var ctx = DiscoveryTestSetup.CreateContext(Substitute.For<IDiscoveryService>());

        _medias = Substitute.For<IMediaService>();
        _medias.GetArtistTopTracksAsync(_artistId, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<LiteMusicTrackDto>)[]);
        _medias.GetSimilarMusicArtistsAsync(_artistId, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<LiteMusicArtistDto>)[]);
        ctx.Services.AddSingleton(_medias);

        // The pictures of the server keep their address: a test reads which one the page shows.
        _server = Substitute.For<IK7ServerService>();
        _server.GetAbsoluteUri(Arg.Any<string?>())
            .Returns(call => call.Arg<string?>() is { } path ? new Uri($"https://k7.test{path}") : null);
        ctx.Services.AddSingleton(_server);

        var preferences = Substitute.For<IServerPreferencesService>();
        preferences.GetMusicIntelligenceStatusAsync(Arg.Any<CancellationToken>()).Returns(new MusicIntelligenceStatusDto());
        ctx.Services.AddSingleton(preferences);
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(Substitute.For<ILibraryService>());

        ctx.ComponentFactories.AddStub<MediaPageBackdrop>();
        ctx.ComponentFactories.AddStub<PersonRole>();
        ctx.ComponentFactories.AddStub<TrackContextMenu>();
        ctx.ComponentFactories.AddStub<DownloadAllButton>();
        ctx.ComponentFactories.AddStub<K7Menu>();
        ctx.ComponentFactories.AddStub<RatingStars>();
        return ctx;
    }

    private static MetadataPictureDto Picture(MetadataPictureType type, string name, string? color = null) =>
        new() { Id = Guid.NewGuid(), Type = type, Uri = new Uri($"/pictures/{name}", UriKind.Relative), DominantColor = color };

    private void SetArtist(params MetadataPictureDto[] pictures) =>
        _medias.GetMediaAsync(_artistId, Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(new MusicArtistDto
        {
            Id = _artistId,
            Title = "Daft Punk",
            Biography = "Two robots from Paris.",
            Country = "France",
            Pictures = pictures,
            Albums =
            [
                new MusicAlbumDto { Id = Guid.NewGuid(), Title = "Discovery", ReleaseDate = new DateOnly(2001, 3, 12) },
                new MusicAlbumDto { Id = Guid.NewGuid(), Title = "Homework", ReleaseDate = new DateOnly(1997, 1, 20) }
            ]
        });

    private void SetTracks(params string[] titles) =>
        _medias.GetLiteMediasAsync(Arg.Any<GetMediasWithPaginationQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedListDto<LiteMediaDto>
            {
                Items = [.. titles.Select(title => (LiteMediaDto)new LiteMusicTrackDto { Id = Guid.NewGuid(), Title = title, IndexedFileId = Guid.NewGuid(), Duration = 200 })]
            });

    private static IRenderedComponent<MusicArtistDetail> RenderPage(BunitContext ctx) =>
        ctx.Render<MusicArtistDetail>(parameters => parameters.Add(page => page.Id, _artistId.ToString()));

    [Test]
    public void Page_ShouldShowTheArtistInTheFrameOfAMediaPage_WithWhatThereIsToDo()
    {
        using var ctx = CreateContext();
        SetArtist();
        SetTracks("One More Time");

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find(".media-hero-title").TextContent.Should().Be("Daft Punk"));
        cut.Find(".media-page-scroll [data-tv-scroll-zone='main'] .media-hero").Should().NotBeNull();
        cut.Find("[data-testid='media-hero-overview'] .movie-overview").TextContent.Should().Be("Two robots from Paris.");
        cut.Markup.Should().Contain("France");
        cut.Find("[data-tv-scroll-zone='actions'] [data-initial-focus]").TextContent.Should().Contain("PlayAll");
        cut.Find("[data-tv-scroll-zone='actions']").TextContent.Should().Contain("Shuffle");
    }

    [Test]
    public void Page_ShouldKeepTheAlbumsAndTheTracksUnderTheHero()
    {
        using var ctx = CreateContext();
        SetArtist();
        SetTracks("One More Time", "Aerodynamic");

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.FindAll("[data-tv-scroll-zone='below'] [data-testid='artist-albums'] .stub-card")
            .Select(card => card.TextContent).Should().Equal("Discovery", "Homework"));
        cut.Find("[data-testid='artist-albums'] .stub-card").GetAttribute("href").Should().StartWith("/music/albums/");
        cut.Find("[data-testid='artist-top-tracks']").TextContent.Should().Contain("One More Time").And.Contain("Aerodynamic");
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeTrue();
        cut.FindAll(".media-hero-scroll-hint").Should().ContainSingle();
    }

    [Test]
    public void Page_ShouldPutTheWidePictureOfTheArtistBehindIt()
    {
        using var ctx = CreateContext();
        SetArtist(Picture(MetadataPictureType.Poster, "poster", "#112233"), Picture(MetadataPictureType.Backdrop, "fanart", "#445566"));
        SetTracks();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.FindComponent<Stub<MediaPageBackdrop>>().Instance.Parameters.Get(backdrop => backdrop.ImageUrl)
            .Should().StartWith("https://k7.test/pictures/fanart"));
        cut.FindComponent<Stub<MediaPageBackdrop>>().Instance.Parameters.Get(backdrop => backdrop.DominantColor).Should().Be("#445566");
        cut.FindComponent<Stub<MediaHeroPoster>>().Instance.Parameters.Get(poster => poster.Src).Should().StartWith("https://k7.test/pictures/poster");
    }

    [Test]
    public void Page_ShouldShowThePictureAtOnce_WhenTheTracksAreStillLoading()
    {
        using var ctx = CreateContext();
        SetArtist(Picture(MetadataPictureType.Backdrop, "fanart", "#445566"));
        _medias.GetArtistTopTracksAsync(_artistId, Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<IReadOnlyList<LiteMusicTrackDto>>().Task);

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.FindComponent<Stub<MediaPageBackdrop>>().Instance.Parameters.Get(backdrop => backdrop.ImageUrl)
            .Should().StartWith("https://k7.test/pictures/fanart"));
        cut.Find("[aria-busy=true]").Should().NotBeNull();
        cut.FindAll(".media-hero-title").Should().BeEmpty();
    }

    [Test]
    public void Page_ShouldKeepThePortraitBehindIt_WhenTheServerHasNoWidePicture()
    {
        using var ctx = CreateContext();
        SetArtist(Picture(MetadataPictureType.Poster, "poster", "#112233"));
        SetTracks();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.FindComponent<Stub<MediaPageBackdrop>>().Instance.Parameters.Get(backdrop => backdrop.ImageUrl)
            .Should().StartWith("https://k7.test/pictures/poster"));
        cut.FindComponent<Stub<MediaPageBackdrop>>().Instance.Parameters.Get(backdrop => backdrop.DominantColor).Should().Be("#112233");
    }

    [Test]
    public void Page_ShouldHaveNothingToScrollTo_WhenTheArtistHasNoAlbumNorTrack()
    {
        using var ctx = CreateContext();
        _medias.GetMediaAsync(_artistId, Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(new MusicArtistDto { Id = _artistId, Title = "Daft Punk" });
        SetTracks();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find(".media-hero-title").TextContent.Should().Be("Daft Punk"));
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeFalse();
        cut.FindAll(".media-hero-scroll-hint").Should().BeEmpty();
        cut.FindAll("[data-tv-scroll-zone='below']").Should().BeEmpty();
    }

    [Test]
    public void Page_ShouldSayThereIsNoSuchArtist_WhenTheAddressNamesNone()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MusicArtistDetail>(parameters => parameters.Add(page => page.Id, "not-an-id"));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("NotFoundTitle"));
        _medias.DidNotReceive().GetMediaAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>(), Arg.Any<bool>());
    }

    [Test]
    public void Page_ShouldSayTheServerFailed_AndReadAgainOnDemand()
    {
        using var ctx = CreateContext();
        SetArtist();
        var artist = _medias.GetMediaAsync(_artistId, CancellationToken.None, false);
        var down = true;
        _medias.GetMediaAsync(_artistId, Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(_ => down ? throw new HttpRequestException("down") : artist);

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("LoadFailedTitle"));

        down = false;
        cut.Find("[data-testid='load-retry']").Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-hero-name']").Should().NotBeNull());
    }
}
