using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class DiscoverGenreRowTests
{
    private static readonly IReadOnlyList<ExternalGenreDto> _albumGenres =
    [
        new ExternalGenreDto { Id = "hip hop", Name = "Hip-hop" },
        new ExternalGenreDto { Id = "jazz", Name = "Jazz" }
    ];

    private static IRenderedComponent<DiscoverGenreRow> Render(BunitContext ctx, MediaType mediaType, IReadOnlyList<ExternalGenreDto> genres) =>
        ctx.Render<DiscoverGenreRow>(parameters => parameters
            .Add(row => row.Title, "Browse by genre")
            .Add(row => row.MediaType, mediaType)
            .Add(row => row.Genres, genres));

    [Test]
    public void Render_ShouldShowOneCardPerGenre_UnderTheTitle()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.MusicAlbum, _albumGenres);

        cut.Find(".stub-carousel h2").TextContent.Should().Be("Browse by genre");
        cut.FindAll(".k7-category-card__title").Select(title => title.TextContent).Should().Equal("Hip-hop", "Jazz");
        cut.FindAll(".k7-category-card--line").Should().HaveCount(2);
    }

    [Test]
    public void Render_ShouldEndOnTheWayBackToTheStart()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.MusicAlbum, _albumGenres);

        cut.FindComponent<CarouselStub>().Instance.Others.Should().BeNull("the way back is what a carousel shows by default");
    }

    [Test]
    public void Render_ShouldShowNothing_WithoutGenre()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.Movie, []);

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowPlaceholders_WhenSkeleton()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<DiscoverGenreRow>(parameters => parameters.Add(row => row.Skeleton, true));

        cut.FindAll(".discover-genre-row__placeholder").Should().NotBeEmpty();
        cut.FindAll(".k7-category-card").Should().BeEmpty();
    }

    [Test]
    public void Card_ShouldOpenTheAlbumsOfTheGenre_InTheBrowseView()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = Render(ctx, MediaType.MusicAlbum, _albumGenres);

        cut.Find("[data-testid='discover-genre-hip hop']").Click();

        navigation.Uri.Should().EndWith("/discover/browse?type=albums&genre=hip%20hop");
        DiscoverBrowseRoutes.Parse(navigation.Uri).Should().BeEquivalentTo(new DiscoverBrowseQuery
        {
            MediaType = MediaType.MusicAlbum,
            GenreId = "hip hop",
            Sort = ExternalBrowseSort.ReleaseDate
        });
    }

    [Test]
    public void Card_ShouldTakeAToneAndAnIcon_TheSameForAGenreEachTime()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = Render(ctx, MediaType.MusicAlbum, _albumGenres);

        var style = cut.Find(".k7-category-card").GetAttribute("style");
        style.Should().Contain($"--card-tone:{CardTones.Tile(DiscoverGenreTones.For("hip hop"))}");
        DiscoverGenreTones.For("hip hop").Should().Be(DiscoverGenreTones.For("hip hop"));
        cut.FindAll(".ph-microphone-stage").Should().ContainSingle();
        DiscoverGenreTones.All.Should().Contain(DiscoverGenreTones.For("jazz"));
    }
}
